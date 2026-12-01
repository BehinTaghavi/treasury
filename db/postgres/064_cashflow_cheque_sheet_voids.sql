-- Cheque sheets spoiled by the printer and voided (cheque printing, step 4; owner's answer to Q17, 1 Dec 2026: «ابطال و ممهور به مهر
-- باطل شد و با ذکر دلیل در سیستم اسکن و آرشیو شود»). The sheet is voided in its cheque book (cheque_book_sheet, use 'Voided') and the
-- cheque moves to another sheet; this keeps the reason, the scan of the stamped sheet, the user and the time.
CREATE TABLE IF NOT EXISTS cashflow.cheque_sheet_void (
    id              uuid         PRIMARY KEY,
    instrument_id   uuid         NOT NULL,
    cheque_book_id  uuid         NOT NULL,
    voided_number   text         NOT NULL CHECK (btrim(voided_number) <> ''),
    new_number      text         NOT NULL CHECK (btrim(new_number) <> '' AND new_number <> voided_number),
    reason          text         NOT NULL CHECK (length(btrim(reason)) BETWEEN 1 AND 300),
    file_name       text         NOT NULL CHECK (length(file_name) BETWEEN 1 AND 200),
    content_type    text         NOT NULL CHECK (content_type IN ('application/pdf', 'image/jpeg', 'image/png')),
    data            bytea        NOT NULL CHECK (octet_length(data) BETWEEN 1 AND 5242880),
    voided_by       text         NOT NULL CHECK (btrim(voided_by) <> ''),
    voided_at       timestamptz  NOT NULL,
    -- How many prints the cheque had when the sheet was voided: later prints are on the new sheet (the first needs no reason).
    prints_before   integer      NOT NULL DEFAULT 0 CHECK (prints_before >= 0)
);
CREATE INDEX IF NOT EXISTS cheque_sheet_void_of_instrument ON cashflow.cheque_sheet_void (instrument_id, voided_at);

GRANT SELECT, INSERT ON cashflow.cheque_sheet_void TO cashflow_svc;
GRANT SELECT, INSERT ON cashflow.cheque_sheet_void TO treasury_migrator;
GRANT SELECT ON cashflow.cheque_sheet_void TO treasury_readonly;
