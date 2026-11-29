-- Payment requests in two stages (owner, 29 Nov 2026): the requester registers the request without «نحوه پرداخت» (state 'Registered',
-- waiting for the treasurer); the treasurer completes the payment method with «ثبت نحوه پرداخت» and the request is then pending approval
-- (new state 'PendingApproval', «در حال تایید»), then approved, paid or cancelled. docs/decisions.md, 29 Nov 2026.

-- The payment method is empty until the treasurer sets it.
ALTER TABLE requests.payment_request ALTER COLUMN method DROP NOT NULL;

-- Who completed «نحوه پرداخت», and when (null for requests registered before this script and for those still waiting).
ALTER TABLE requests.payment_request ADD COLUMN IF NOT EXISTS payment_set_by text;
ALTER TABLE requests.payment_request ADD COLUMN IF NOT EXISTS payment_set_at timestamptz;

ALTER TABLE requests.payment_request DROP CONSTRAINT IF EXISTS payment_request_state_check;
ALTER TABLE requests.payment_request DROP CONSTRAINT IF EXISTS payment_request_state_known;
ALTER TABLE requests.payment_request ADD CONSTRAINT payment_request_state_known
    CHECK (state IN ('Registered', 'PendingApproval', 'Approved', 'Paid', 'Cancelled'));

-- Only a request still waiting for the treasurer (or cancelled while waiting) has no payment method, and without a method there is
-- nothing that belongs to one (receiving account, card, account paid from, due date).
ALTER TABLE requests.payment_request DROP CONSTRAINT IF EXISTS payment_request_method_when_needed;
ALTER TABLE requests.payment_request ADD CONSTRAINT payment_request_method_when_needed CHECK (
    method IS NOT NULL
    OR (state IN ('Registered', 'Cancelled') AND transfer_account IS NULL AND card_number IS NULL AND pay_from_id IS NULL AND due_date IS NULL));

-- Requests registered before the two stages already carry the method typed with them: they are pending approval. Open years only
-- (a closed year is read-only); the script runs at every start, and new requests waiting for the treasurer have no method, so they stay.
UPDATE requests.payment_request
   SET state = 'PendingApproval'
 WHERE state = 'Registered' AND method IS NOT NULL
   AND fiscal_year IN (SELECT fiscal_year FROM cashflow.fiscal_period WHERE status = 'Open');

-- The treasurer's list (waiting for the payment method) and the list pending approval.
CREATE INDEX IF NOT EXISTS payment_request_open ON requests.payment_request (fiscal_year, state) WHERE state IN ('Registered', 'PendingApproval');
