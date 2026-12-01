-- Payments (پرداخت‌ها), 29 Nov 2026: payment sheets («برگ پرداخت») that pay approved payment requests by cheques, cash from a cash desk
-- or promissory notes the company issues (new-version manual «ج-عملیات پرداخت»; the note payment is the reverse of the note receipt).
-- Each kind is numbered per fiscal year like the receipts. The sheet's rules are in the domain (Treasury.Cashflow.Domain.Payments.Payment);
-- what the sheet says is kept as JSON of PaymentSnapshot in data, with the columns the lists and reports search by. The cheques and notes
-- are rows of cashflow.instrument (direction 'Issued') whose payment_id is the sheet's id. Transactional, so LIST-partitioned by fiscal year.
CREATE TABLE IF NOT EXISTS cashflow.payment (
    fiscal_year              integer        NOT NULL,
    id                       uuid           NOT NULL,
    kind                     text           NOT NULL CHECK (kind IN ('Cheques', 'Cash', 'Notes')),
    number                   integer        NOT NULL CHECK (number > 0),
    payment_date             date           NOT NULL,
    payment_request_id       uuid           NOT NULL,
    beneficiary_detail_code  text           NOT NULL,
    total                    numeric(20, 2) NOT NULL CHECK (total > 0),
    currency                 char(3)        NOT NULL,
    total_rial               numeric(22, 0) NOT NULL CHECK (total_rial > 0),
    state                    text           NOT NULL CHECK (state IN ('Recorded')),
    data                     jsonb          NOT NULL,
    recorded_by              text           NOT NULL,
    recorded_at              timestamptz    NOT NULL,
    version                  bigint         NOT NULL DEFAULT 1,
    created_at               timestamptz    NOT NULL DEFAULT now(),
    PRIMARY KEY (fiscal_year, id),
    CONSTRAINT payment_number_per_kind UNIQUE (fiscal_year, kind, number)
) PARTITION BY LIST (fiscal_year);
CREATE INDEX IF NOT EXISTS payment_by_id ON cashflow.payment (id);
CREATE INDEX IF NOT EXISTS payment_by_request ON cashflow.payment (payment_request_id);
CREATE INDEX IF NOT EXISTS instrument_by_payment ON cashflow.instrument (payment_id) WHERE payment_id IS NOT NULL;

-- Last number given per year and kind; locked by the UPDATE until the transaction ends (as cashflow.receipt_number).
CREATE TABLE IF NOT EXISTS cashflow.payment_number (
    fiscal_year  integer NOT NULL,
    kind         text    NOT NULL CHECK (kind IN ('Cheques', 'Cash', 'Notes')),
    last_number  integer NOT NULL CHECK (last_number >= 0),
    PRIMARY KEY (fiscal_year, kind)
);

-- A payment sheet has a voucher of its own (step 0, like a receipt). The checks on the source (030: the list of sources and "a receipt's
-- step is 0") are replaced, whatever name PostgreSQL gave them, and added again below.
DO $$
DECLARE
    c record;
BEGIN
    FOR c IN
        SELECT conname FROM pg_constraint
        WHERE conrelid = 'cashflow.voucher'::regclass AND contype = 'c' AND pg_get_constraintdef(oid) LIKE '%source%'
          AND conname NOT IN ('voucher_source_known', 'voucher_step_of_source')
    LOOP
        EXECUTE format('ALTER TABLE cashflow.voucher DROP CONSTRAINT %I', c.conname);
    END LOOP;
END
$$;
-- The sources of 049 (transfers between the company's accounts, steps 0-4) plus 'Payment' (step 0).
-- NOT VALID: 054 widens these (petty cash statements), and every start runs all scripts again.
ALTER TABLE cashflow.voucher DROP CONSTRAINT IF EXISTS voucher_source_known;
ALTER TABLE cashflow.voucher ADD CONSTRAINT voucher_source_known CHECK (source IN ('Receipt', 'ChequeStep', 'Transfer', 'Payment')) NOT VALID;
ALTER TABLE cashflow.voucher DROP CONSTRAINT IF EXISTS voucher_step_of_source;
ALTER TABLE cashflow.voucher ADD CONSTRAINT voucher_step_of_source CHECK (
    source IN ('Receipt', 'Payment') AND step = 0 OR source = 'ChequeStep' AND step >= 1 OR source = 'Transfer' AND step BETWEEN 0 AND 4) NOT VALID;

-- New fixed accounts of the voucher template (owner's table: «پرداخت چک مدت دار», «پرداخت سفته عادی», «پرداخت چک انتظامی», «پرداخت سفته
-- انتظامی»): «اسناد پرداختنی» (already in 049), «چک انتظامی به عهده شرکت», «سفته انتظامی به عهده شرکت», beside 049's «وجوه در راه» and
-- «هزینه کارمزد خدمات بانکی». NOT VALID: 061 («سود و زیان تسعیر نرخ ارز») widens the list and is the last script that defines it;
-- every start runs all scripts again, and rows that already use the later values must not stop this one.
ALTER TABLE cashflow.voucher_account DROP CONSTRAINT IF EXISTS voucher_account_key_known;
ALTER TABLE cashflow.voucher_account ADD CONSTRAINT voucher_account_key_known CHECK (account_key IN (
    'ChequesInCashDesk', 'ChequesInCollection', 'ProtestedCheques', 'GuaranteeChequesForCompany', 'GuaranteeCounterpart', 'BadDebts',
    'ProtestedChequesInLegal', 'GuaranteeChequesInLegal', 'GuaranteeNotesForCompany', 'NotesInCollection', 'FundsInTransit', 'BankFees',
    'NotesPayable', 'GuaranteeChequesByCompany', 'GuaranteeNotesByCompany')) NOT VALID;

-- A year's partitions now include the payment sheets. Same body as 049, plus the payment partition.
CREATE OR REPLACE FUNCTION cashflow.ensure_fiscal_year_partitions(p_year integer)
RETURNS void
LANGUAGE plpgsql
AS $$
DECLARE
    t text;
BEGIN
    EXECUTE format('CREATE TABLE IF NOT EXISTS cashflow.%I PARTITION OF cashflow.instrument FOR VALUES IN (%s)', 'instrument_fy' || p_year, p_year);
    EXECUTE format('CREATE TABLE IF NOT EXISTS cashflow.%I PARTITION OF cashflow.instrument_event FOR VALUES IN (%s)', 'instrument_event_fy' || p_year, p_year);
    EXECUTE format('CREATE TABLE IF NOT EXISTS cashflow.%I PARTITION OF cashflow.receipt FOR VALUES IN (%s)', 'receipt_fy' || p_year, p_year);
    EXECUTE format('CREATE TABLE IF NOT EXISTS cashflow.%I PARTITION OF cashflow.voucher FOR VALUES IN (%s)', 'voucher_fy' || p_year, p_year);
    EXECUTE format('CREATE TABLE IF NOT EXISTS cashflow.%I PARTITION OF cashflow.instrument_file FOR VALUES IN (%s)', 'instrument_file_fy' || p_year, p_year);
    EXECUTE format('CREATE TABLE IF NOT EXISTS cashflow.%I PARTITION OF cashflow.bank_transfer FOR VALUES IN (%s)', 'bank_transfer_fy' || p_year, p_year);
    EXECUTE format('CREATE TABLE IF NOT EXISTS cashflow.%I PARTITION OF cashflow.payment FOR VALUES IN (%s)', 'payment_fy' || p_year, p_year);
    FOREACH t IN ARRAY ARRAY['instrument_fy' || p_year, 'instrument_event_fy' || p_year, 'receipt_fy' || p_year, 'voucher_fy' || p_year,
                             'instrument_file_fy' || p_year, 'bank_transfer_fy' || p_year, 'payment_fy' || p_year]
    LOOP
        EXECUTE format('ALTER TABLE cashflow.%I OWNER TO treasury_owner', t);
    END LOOP;
END
$$;

-- Payment sheets of a closed year are read-only like its receipts. Same body as 049, plus the payment partition.
CREATE OR REPLACE FUNCTION cashflow.close_fiscal_year(p_year integer)
RETURNS void
LANGUAGE plpgsql
AS $$
DECLARE
    t text;
BEGIN
    UPDATE cashflow.fiscal_period SET status = 'Closed' WHERE fiscal_year = p_year;
    IF NOT FOUND THEN
        RAISE EXCEPTION 'Fiscal year % does not exist', p_year;
    END IF;

    FOREACH t IN ARRAY ARRAY['cashflow.instrument_event_fy' || p_year, 'cashflow.receipt_fy' || p_year, 'cashflow.voucher_fy' || p_year,
                             'cashflow.instrument_file_fy' || p_year, 'cashflow.bank_transfer_fy' || p_year, 'cashflow.payment_fy' || p_year,
                             'requests.payment_request_fy' || p_year, 'requests.request_file_fy' || p_year]
    LOOP
        EXECUTE format('DROP TRIGGER IF EXISTS closed_year_guard ON %s', t);
        EXECUTE format(
            'CREATE TRIGGER closed_year_guard BEFORE INSERT OR UPDATE OR DELETE ON %s FOR EACH ROW EXECUTE FUNCTION cashflow.reject_change_in_closed_year(%L)',
            t, p_year);
    END LOOP;
    -- Note: the instrument partition of a closed year stays writable on purpose: a cheque received in 1404 and
    -- cleared in 1405 changes state after 1404 is closed. Its new step is written in the 1405 event partition.
END
$$;

-- Years opened before this script get their payment partition now; a year closed before gets its guard.
SELECT cashflow.ensure_fiscal_year_partitions(fiscal_year) FROM cashflow.fiscal_period;
DO $$
DECLARE
    y integer;
BEGIN
    FOR y IN SELECT fiscal_year FROM cashflow.fiscal_period WHERE status = 'Closed'
    LOOP
        EXECUTE format('DROP TRIGGER IF EXISTS closed_year_guard ON cashflow.%I', 'payment_fy' || y);
        EXECUTE format(
            'CREATE TRIGGER closed_year_guard BEFORE INSERT OR UPDATE OR DELETE ON cashflow.%I FOR EACH ROW EXECUTE FUNCTION cashflow.reject_change_in_closed_year(%L)',
            'payment_fy' || y, y);
    END LOOP;
END
$$;

-- A payment sheet is written once; it is not changed or deleted (a cancellation will be a step of its own).
REVOKE UPDATE, DELETE ON cashflow.payment FROM cashflow_svc;
GRANT SELECT, INSERT ON cashflow.payment TO cashflow_svc, treasury_migrator;
GRANT SELECT, INSERT, UPDATE ON cashflow.payment_number TO cashflow_svc, treasury_migrator;
GRANT SELECT ON cashflow.payment, cashflow.payment_number TO treasury_readonly;
