-- Payment requests in two stages (owner, 29 Nov 2026): the requester registers the request without «نحوه پرداخت» (state 'Registered',
-- waiting for the treasurer); the treasurer completes the payment method with «ثبت نحوه پرداخت» and the request is then pending approval
-- (new state 'PendingApproval', «در حال تایید»), then approved, paid or cancelled. docs/decisions.md, 29 Nov 2026.
-- Answer to QR4 (30 Nov 2026): the treasurer may return a request to the requester with the reason (new state 'Returned'); the
-- requester corrects it and registers it again.
-- Numbered 057 when pull request #27 was joined with #26 (whose scripts reach 056); it was 043 on its own branch.

-- The payment method is empty until the treasurer sets it.
ALTER TABLE requests.payment_request ALTER COLUMN method DROP NOT NULL;

-- Who completed «نحوه پرداخت», and when (null for requests registered before this script and for those still waiting).
ALTER TABLE requests.payment_request ADD COLUMN IF NOT EXISTS payment_set_by text;
ALTER TABLE requests.payment_request ADD COLUMN IF NOT EXISTS payment_set_at timestamptz;

-- The last return to the requester: reason, who and when (kept after the request is registered again).
ALTER TABLE requests.payment_request ADD COLUMN IF NOT EXISTS return_reason text;
ALTER TABLE requests.payment_request ADD COLUMN IF NOT EXISTS returned_by text;
ALTER TABLE requests.payment_request ADD COLUMN IF NOT EXISTS returned_at timestamptz;

ALTER TABLE requests.payment_request DROP CONSTRAINT IF EXISTS payment_request_state_check;
ALTER TABLE requests.payment_request DROP CONSTRAINT IF EXISTS payment_request_state_known;
ALTER TABLE requests.payment_request ADD CONSTRAINT payment_request_state_known
    CHECK (state IN ('Registered', 'PendingApproval', 'Returned', 'Approved', 'Paid', 'Cancelled'));

ALTER TABLE requests.payment_request DROP CONSTRAINT IF EXISTS payment_request_return_reason;
ALTER TABLE requests.payment_request ADD CONSTRAINT payment_request_return_reason CHECK (state <> 'Returned' OR coalesce(btrim(return_reason), '') <> '');

-- Only a request still waiting for the treasurer, returned to the requester (its payment part is cleared) or cancelled before either
-- has no payment method, and without a method there is
-- nothing that belongs to one (receiving account, card, account paid from, due date, the received cheque of «ثبت انتقال (خرج چک)», the
-- company's account of «نقل و انتقال بین بانک‌های شرکت»).
ALTER TABLE requests.payment_request DROP CONSTRAINT IF EXISTS payment_request_method_when_needed;
ALTER TABLE requests.payment_request ADD CONSTRAINT payment_request_method_when_needed CHECK (
    method IS NOT NULL
    OR (state IN ('Registered', 'Returned', 'Cancelled') AND transfer_account IS NULL AND card_number IS NULL AND pay_from_id IS NULL AND due_date IS NULL
        AND cheque_id IS NULL AND transfer_to_account_id IS NULL));

-- Requests registered before the two stages already carry the method typed with them: they are pending approval. Open years only
-- (a closed year is read-only); the script runs at every start, and new requests waiting for the treasurer have no method, so they stay.
UPDATE requests.payment_request
   SET state = 'PendingApproval'
 WHERE state = 'Registered' AND method IS NOT NULL
   AND fiscal_year IN (SELECT fiscal_year FROM cashflow.fiscal_period WHERE status = 'Open');

-- The lists of requests not yet approved: waiting for the treasurer, pending approval, returned to the requester.
DROP INDEX IF EXISTS requests.payment_request_open;
CREATE INDEX IF NOT EXISTS payment_request_not_approved ON requests.payment_request (fiscal_year, state) WHERE state IN ('Registered', 'PendingApproval', 'Returned');
