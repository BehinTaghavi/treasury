-- «نقل و انتقال» and «کارت به کارت» payment sheets (owner's answer to QE11, 29 Nov 2026): kind 'Transfer', numbered per year like the other
-- kinds. What the sheet says (bank account, method, tracking number, destination) is in data, as for the other kinds; the balances read
-- data->>'bankAccountId' (PostgresBalanceMovements). The last script that lists the kinds: it checks every row.
ALTER TABLE cashflow.payment DROP CONSTRAINT IF EXISTS payment_kind_check;
ALTER TABLE cashflow.payment DROP CONSTRAINT IF EXISTS payment_kind_known;
ALTER TABLE cashflow.payment ADD CONSTRAINT payment_kind_known CHECK (kind IN ('Cheques', 'Cash', 'Notes', 'Transfer'));
ALTER TABLE cashflow.payment_number DROP CONSTRAINT IF EXISTS payment_number_kind_check;
ALTER TABLE cashflow.payment_number DROP CONSTRAINT IF EXISTS payment_number_kind_known;
ALTER TABLE cashflow.payment_number ADD CONSTRAINT payment_number_kind_known CHECK (kind IN ('Cheques', 'Cash', 'Notes', 'Transfer'));
