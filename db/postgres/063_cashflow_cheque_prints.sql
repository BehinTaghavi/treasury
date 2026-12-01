-- Every print of an issued cheque (owner's answer to Q17, 1 Dec 2026: «هر چاپ لازم است با نام کاربر و زمان ثبت شود»). Sequence 1 is the
-- first print; a later one carries its reason (cashflow-svc: Domain ChequePrint). A spoiled sheet is voided instead (step 4).
CREATE TABLE IF NOT EXISTS cashflow.cheque_print (
    id             uuid         PRIMARY KEY,
    instrument_id  uuid         NOT NULL,
    sequence       integer      NOT NULL CHECK (sequence > 0),
    format_id      uuid,
    printed_by     text         NOT NULL CHECK (btrim(printed_by) <> ''),
    printed_at     timestamptz  NOT NULL,
    reason         text         CHECK (reason IS NULL OR length(reason) BETWEEN 1 AND 300),
    CONSTRAINT cheque_print_once UNIQUE (instrument_id, sequence),
    CONSTRAINT cheque_print_reason_after_first CHECK (sequence = 1 OR reason IS NOT NULL)
);

GRANT SELECT, INSERT ON cashflow.cheque_print TO cashflow_svc;
GRANT SELECT, INSERT ON cashflow.cheque_print TO treasury_migrator;
GRANT SELECT ON cashflow.cheque_print TO treasury_readonly;
