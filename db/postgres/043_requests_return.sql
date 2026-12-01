-- «عودت درخواست وجه» (owner, 1 Dec 2026): a payment request that is not yet approved may be returned to its requester for correction,
-- with the reason. New state 'Returned'; once corrected the request is 'Registered' again and waits for approval. The last return (reason,
-- user, time) is kept after the correction so the approver sees why it came back. The rule itself is in the domain (PaymentRequest.Return).
ALTER TABLE requests.payment_request ADD COLUMN IF NOT EXISTS return_reason text;
ALTER TABLE requests.payment_request ADD COLUMN IF NOT EXISTS returned_by text;
ALTER TABLE requests.payment_request ADD COLUMN IF NOT EXISTS returned_at timestamptz;

-- The list of states of 026 (its unnamed column check) is replaced by a named one that includes 'Returned'. 026 creates the table only
-- once (IF NOT EXISTS), so running every script again never brings the shorter list back.
ALTER TABLE requests.payment_request DROP CONSTRAINT IF EXISTS payment_request_state_check;
ALTER TABLE requests.payment_request DROP CONSTRAINT IF EXISTS payment_request_state_known;
ALTER TABLE requests.payment_request ADD CONSTRAINT payment_request_state_known
    CHECK (state IN ('Registered', 'Returned', 'Approved', 'Paid', 'Cancelled'));

ALTER TABLE requests.payment_request DROP CONSTRAINT IF EXISTS payment_request_return_complete;
ALTER TABLE requests.payment_request ADD CONSTRAINT payment_request_return_complete
    CHECK ((return_reason IS NULL) = (returned_by IS NULL) AND (return_reason IS NULL) = (returned_at IS NULL)
           AND (state <> 'Returned' OR return_reason IS NOT NULL));
