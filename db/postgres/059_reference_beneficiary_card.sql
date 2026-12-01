-- Owner's report no. 3 on the cloud treasury (30 Nov 2026), item 6: «ذینفع میتواند بجای حساب بانکی کارت بانک داشته باشد ... محلی برای ثبت
-- شماره کارت ذینفع (۱۶ رقم)». The card (16 digits; the Luhn check digit is checked by reference-svc) is paid card to card, bank to card or
-- cash desk to card. One card belongs to one person (items 8 and 12: no duplicates); the other identifying fields (national code or ID,
-- account number, Sheba, postal code) are compared by reference-svc when an entry is saved, because entries saved before this rule
-- may already share them.
ALTER TABLE reference.beneficiary ADD COLUMN IF NOT EXISTS card_number text CONSTRAINT beneficiary_card_number CHECK (card_number ~ '^[0-9]{16}$');
CREATE UNIQUE INDEX IF NOT EXISTS beneficiary_unique_card ON reference.beneficiary (card_number) WHERE card_number IS NOT NULL;
