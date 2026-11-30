-- Petty cash statements («ثبت پرداخت های تنخواه گردان», new-version manual), 29 Nov 2026: the payments a petty cash holder made, entered
-- as a draft and then recorded; numbered per fiscal year. The statement's rules are in the domain (PettyCashStatement); what it says is
-- kept as JSON of PettyCashStatementSnapshot in data, with the columns the lists search by. A draft is changed (version-checked); a
-- recorded statement is not changed except to name its replenishment request. Transactional, so LIST-partitioned by fiscal year.
CREATE TABLE IF NOT EXISTS cashflow.petty_cash_statement (
    fiscal_year         integer        NOT NULL,
    id                  uuid           NOT NULL,
    number              integer        NOT NULL CHECK (number > 0),
    statement_date      date           NOT NULL,
    fund_id             uuid           NOT NULL,
    holder_detail_code  text           NOT NULL,
    approved_total      numeric(22, 0) NOT NULL CHECK (approved_total >= 0),
    state               text           NOT NULL CHECK (state IN ('Draft', 'Recorded')),
    data                jsonb          NOT NULL,
    version             bigint         NOT NULL DEFAULT 1,
    created_at          timestamptz    NOT NULL DEFAULT now(),
    updated_at          timestamptz    NOT NULL DEFAULT now(),
    PRIMARY KEY (fiscal_year, id),
    CONSTRAINT petty_cash_statement_number_once UNIQUE (fiscal_year, number)
) PARTITION BY LIST (fiscal_year);
CREATE INDEX IF NOT EXISTS petty_cash_statement_by_id ON cashflow.petty_cash_statement (id);
CREATE INDEX IF NOT EXISTS petty_cash_statement_by_fund ON cashflow.petty_cash_statement (fund_id, statement_date);

CREATE TABLE IF NOT EXISTS cashflow.petty_cash_statement_number (
    fiscal_year  integer PRIMARY KEY,
    last_number  integer NOT NULL CHECK (last_number >= 0)
);

-- A statement has a voucher of its own (step 0). The last script that defines the sources: it checks every row.
ALTER TABLE cashflow.voucher DROP CONSTRAINT IF EXISTS voucher_source_known;
ALTER TABLE cashflow.voucher ADD CONSTRAINT voucher_source_known CHECK (source IN ('Receipt', 'ChequeStep', 'Transfer', 'Payment', 'PettyCash'));
ALTER TABLE cashflow.voucher DROP CONSTRAINT IF EXISTS voucher_step_of_source;
ALTER TABLE cashflow.voucher ADD CONSTRAINT voucher_step_of_source CHECK (
    source IN ('Receipt', 'Payment', 'PettyCash') AND step = 0 OR source = 'ChequeStep' AND step >= 1 OR source = 'Transfer' AND step BETWEEN 0 AND 4);

-- A year's partitions now include the petty cash statements. Same body as 053, plus their partition. This script runs last, so its
-- definitions stand.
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
    EXECUTE format('CREATE TABLE IF NOT EXISTS cashflow.%I PARTITION OF cashflow.petty_cash_statement FOR VALUES IN (%s)', 'petty_cash_statement_fy' || p_year, p_year);
    FOREACH t IN ARRAY ARRAY['instrument_fy' || p_year, 'instrument_event_fy' || p_year, 'receipt_fy' || p_year, 'voucher_fy' || p_year,
                             'instrument_file_fy' || p_year, 'bank_transfer_fy' || p_year, 'payment_fy' || p_year, 'petty_cash_statement_fy' || p_year]
    LOOP
        EXECUTE format('ALTER TABLE cashflow.%I OWNER TO treasury_owner', t);
    END LOOP;
END
$$;

-- Statements of a closed year are read-only. Same body as 053, plus their partition.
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
                             'cashflow.petty_cash_statement_fy' || p_year,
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

SELECT cashflow.ensure_fiscal_year_partitions(fiscal_year) FROM cashflow.fiscal_period;
DO $$
DECLARE
    y integer;
BEGIN
    FOR y IN SELECT fiscal_year FROM cashflow.fiscal_period WHERE status = 'Closed'
    LOOP
        EXECUTE format('DROP TRIGGER IF EXISTS closed_year_guard ON cashflow.%I', 'petty_cash_statement_fy' || y);
        EXECUTE format(
            'CREATE TRIGGER closed_year_guard BEFORE INSERT OR UPDATE OR DELETE ON cashflow.%I FOR EACH ROW EXECUTE FUNCTION cashflow.reject_change_in_closed_year(%L)',
            'petty_cash_statement_fy' || y, y);
    END LOOP;
END
$$;

-- A statement is changed (draft, recording, replenishment link) but never deleted.
REVOKE DELETE ON cashflow.petty_cash_statement FROM cashflow_svc;
GRANT SELECT, INSERT, UPDATE ON cashflow.petty_cash_statement, cashflow.petty_cash_statement_number TO cashflow_svc, treasury_migrator;
GRANT SELECT ON cashflow.petty_cash_statement, cashflow.petty_cash_statement_number TO treasury_readonly;
