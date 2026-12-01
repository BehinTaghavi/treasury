-- Cheque printing (owner's answers to Q12–Q18, 1 Dec 2026; docs/domain/cheque-printing.md):
-- * a cheque type may belong to all banks (standard), to one bank (bank_id: all its accounts) or to one account (bank_account_id), so
--   the treasurer can prepare another size or design for a bank when needed (Q12);
-- * each type keeps its layout: the cheque's size and where each value is printed, in millimetres from the top-right corner (JSON,
--   checked by cashflow-svc: Domain ChequeLayout). Types saved before this script start from the uniform Sayad cheque when read.
ALTER TABLE cashflow.cheque_format ADD COLUMN IF NOT EXISTS bank_id uuid;
ALTER TABLE cashflow.cheque_format ADD COLUMN IF NOT EXISTS layout jsonb;
ALTER TABLE cashflow.cheque_format DROP CONSTRAINT IF EXISTS cheque_format_one_scope;
ALTER TABLE cashflow.cheque_format ADD CONSTRAINT cheque_format_one_scope CHECK (bank_id IS NULL OR bank_account_id IS NULL);
ALTER TABLE cashflow.cheque_format DROP CONSTRAINT IF EXISTS cheque_format_layout_object;
ALTER TABLE cashflow.cheque_format ADD CONSTRAINT cheque_format_layout_object CHECK (layout IS NULL OR jsonb_typeof(layout) = 'object');

-- Each print type once per account, once per bank and once among the standard types.
DROP INDEX IF EXISTS cashflow.cheque_format_one_per_type_v2;
CREATE UNIQUE INDEX IF NOT EXISTS cheque_format_one_per_type_v3 ON cashflow.cheque_format (bank_account_id, bank_id, print_type) NULLS NOT DISTINCT;
