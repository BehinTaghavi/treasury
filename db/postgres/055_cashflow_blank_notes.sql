-- «دفتر سفته‌های سفید» (owner's answer to QE10, 29 Nov 2026): batches of blank promissory notes the company bought, with their printed
-- serials and the ceiling printed on them («سقف مبلغ»). Reference data like the cheque books (not partitioned: a batch lives across
-- years). The rules are in the domain (BlankNoteBook); the database keeps each serial used once and the batch's numbers consistent.
CREATE TABLE IF NOT EXISTS cashflow.blank_note_book (
    id              uuid           PRIMARY KEY,
    first_serial    bigint         NOT NULL CHECK (first_serial > 0),
    last_serial     bigint         NOT NULL,
    serial_digits   smallint       NOT NULL CHECK (serial_digits BETWEEN 1 AND 12),
    ceiling         numeric(22, 0) NOT NULL CHECK (ceiling > 0),
    purchased_on    date           NOT NULL,
    purchased_from  text           CHECK (length(purchased_from) <= 200),
    is_active       boolean        NOT NULL DEFAULT true,
    version         bigint         NOT NULL DEFAULT 1,
    created_at      timestamptz    NOT NULL DEFAULT now(),
    CONSTRAINT blank_note_book_range CHECK (last_serial >= first_serial AND last_serial - first_serial < 500)
);

-- A serial is taken once (issued on a note payment sheet, or voided with its reason). The application refuses overlapping batches;
-- the unique serial also stops two batches from handing out the same printed note.
CREATE TABLE IF NOT EXISTS cashflow.blank_note_sheet (
    blank_note_book_id  uuid    NOT NULL REFERENCES cashflow.blank_note_book (id),
    serial              bigint  NOT NULL,
    sheet_use           text    NOT NULL CHECK (sheet_use IN ('Issued', 'Voided')),
    reason              text    CHECK (length(reason) <= 300),
    used_at             timestamptz NOT NULL DEFAULT now(),
    PRIMARY KEY (blank_note_book_id, serial),
    CONSTRAINT blank_note_sheet_serial_once UNIQUE (serial),
    CONSTRAINT blank_note_sheet_void_has_reason CHECK ((sheet_use = 'Voided') = (reason IS NOT NULL))
);

-- Used serials are never changed or removed; a batch with none may be deleted (the application checks it; the delete re-checks).
-- (Default privileges of 002 give the services SELECT, INSERT, UPDATE on every new table: taken back from the used notes.)
REVOKE UPDATE, DELETE ON cashflow.blank_note_sheet FROM cashflow_svc, treasury_migrator;
GRANT SELECT, INSERT, UPDATE, DELETE ON cashflow.blank_note_book TO cashflow_svc;
GRANT SELECT, INSERT ON cashflow.blank_note_sheet TO cashflow_svc;
GRANT SELECT, INSERT, UPDATE ON cashflow.blank_note_book TO treasury_migrator;
GRANT SELECT, INSERT ON cashflow.blank_note_sheet TO treasury_migrator;
GRANT SELECT ON cashflow.blank_note_book, cashflow.blank_note_sheet TO treasury_readonly;
