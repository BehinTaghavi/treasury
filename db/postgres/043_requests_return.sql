-- «عودت درخواست وجه» (owner, 1 Dec 2026): a payment request that is not yet approved may be returned to its requester for correction,
-- with the reason. New state 'Returned'; once corrected the request is 'Registered' again and waits for approval (QR1). The whole history
-- of returns is kept (QR3): JSON list of {reason, returnedBy, returnedAt, correctedBy, correctedAt}, oldest first. The rules are in the
-- domain (PaymentRequest.Return, PaymentRequest.Edit).
ALTER TABLE requests.payment_request ADD COLUMN IF NOT EXISTS returns jsonb NOT NULL DEFAULT '[]'::jsonb;

-- A first version of this script (pull request 36, before the owner asked for the whole history) kept only the last return in three
-- columns. A database that ran it has that return moved into the history, then the columns go.
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM information_schema.columns
               WHERE table_schema = 'requests' AND table_name = 'payment_request' AND column_name = 'return_reason') THEN
        EXECUTE $sql$UPDATE requests.payment_request
            SET returns = jsonb_build_array(jsonb_build_object('reason', return_reason, 'returnedBy', returned_by, 'returnedAt', returned_at))
            WHERE return_reason IS NOT NULL AND returns = '[]'::jsonb$sql$;
    END IF;
END
$$;
ALTER TABLE requests.payment_request DROP CONSTRAINT IF EXISTS payment_request_return_complete;
ALTER TABLE requests.payment_request DROP COLUMN IF EXISTS return_reason;
ALTER TABLE requests.payment_request DROP COLUMN IF EXISTS returned_by;
ALTER TABLE requests.payment_request DROP COLUMN IF EXISTS returned_at;

-- The list of states of 026 (its unnamed column check) is replaced by a named one that includes 'Returned'. 026 creates the table only
-- once (IF NOT EXISTS), so running every script again never brings the shorter list back.
ALTER TABLE requests.payment_request DROP CONSTRAINT IF EXISTS payment_request_state_check;
ALTER TABLE requests.payment_request DROP CONSTRAINT IF EXISTS payment_request_state_known;
ALTER TABLE requests.payment_request ADD CONSTRAINT payment_request_state_known
    CHECK (state IN ('Registered', 'Returned', 'Approved', 'Paid', 'Cancelled'));

-- A returned request has at least one return in its history.
ALTER TABLE requests.payment_request DROP CONSTRAINT IF EXISTS payment_request_returned_has_return;
ALTER TABLE requests.payment_request ADD CONSTRAINT payment_request_returned_has_return
    CHECK (jsonb_typeof(returns) = 'array' AND (state <> 'Returned' OR jsonb_array_length(returns) > 0));
