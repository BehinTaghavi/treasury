-- Owner's report no. 3 on the cloud treasury (30 Nov 2026), items 4 and 5:
-- * two more payment methods under «کارت به کارت»: «بانک به کارت» (BankToCard, from a company bank account) and «صندوق به کارت»
--   (CashDeskToCard, from a company cash desk); all three go to the beneficiary's card (card_number);
-- * «نقل و انتقال (بین بانکی)» says how it is sent: Paya, Satna, Pol or an internal transfer of the same bank (transfer_kind; empty on
--   transfers set before this script);
-- * card to card may name the company's card it is paid from (source_card, one of the cards of the bank account pay_from_id).
ALTER TABLE requests.payment_request ADD COLUMN IF NOT EXISTS transfer_kind text;
ALTER TABLE requests.payment_request ADD COLUMN IF NOT EXISTS source_card text;

ALTER TABLE requests.payment_request DROP CONSTRAINT IF EXISTS payment_request_method_check;
ALTER TABLE requests.payment_request ADD CONSTRAINT payment_request_method_check
    CHECK (method IN ('CurrentCheque', 'PostDatedCheque', 'GuaranteeCheque', 'Cash', 'PromissoryNote', 'GuaranteeNote', 'Transfer', 'CardToCard', 'ChequeTransfer',
        'OwnAccountTransfer', 'BankToCard', 'CashDeskToCard'));

-- 026 tied the card to «کارت به کارت» alone (an unnamed CHECK; its name is looked up); the card now belongs to the three methods
-- paid to a card.
DO $$
DECLARE c record;
BEGIN
    FOR c IN SELECT conname FROM pg_constraint
              WHERE conrelid = 'requests.payment_request'::regclass AND contype = 'c'
                AND pg_get_constraintdef(oid) LIKE '%''CardToCard''%' AND pg_get_constraintdef(oid) LIKE '%card_number IS NOT NULL%'
                AND pg_get_constraintdef(oid) NOT LIKE '%BankToCard%'
    LOOP
        EXECUTE format('ALTER TABLE requests.payment_request DROP CONSTRAINT %I', c.conname);
    END LOOP;
END $$;
ALTER TABLE requests.payment_request DROP CONSTRAINT IF EXISTS payment_request_card_of_card_methods;
ALTER TABLE requests.payment_request ADD CONSTRAINT payment_request_card_of_card_methods
    CHECK (method IS NULL OR (method IN ('CardToCard', 'BankToCard', 'CashDeskToCard')) = (card_number IS NOT NULL));

ALTER TABLE requests.payment_request DROP CONSTRAINT IF EXISTS payment_request_transfer_kind;
ALTER TABLE requests.payment_request ADD CONSTRAINT payment_request_transfer_kind
    CHECK (transfer_kind IS NULL OR (method = 'Transfer' AND transfer_kind IN ('Paya', 'Satna', 'Pol', 'Internal')));
ALTER TABLE requests.payment_request DROP CONSTRAINT IF EXISTS payment_request_source_card;
ALTER TABLE requests.payment_request ADD CONSTRAINT payment_request_source_card
    CHECK (source_card IS NULL OR (method = 'CardToCard' AND source_card ~ '^[0-9]{16}$' AND pay_from_id IS NOT NULL));
