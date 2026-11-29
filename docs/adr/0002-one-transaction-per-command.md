# ADR 0002 — One command, one transaction, one aggregate, transactional outbox

Status: accepted (9 Nov 2026)

Context: the MVC version saves in several steps and undoes failures by hand; the Access program uses no transactions at all.
Decision: each use case runs in `IUnitOfWork.ExecuteAsync`; it changes one aggregate (plus the cheque book when a sheet is reserved), saves once, and writes its events to the outbox table in the same transaction. Every write carries an idempotency key whose result is stored in the same transaction.
Consequence: a failure leaves nothing behind; retries are safe; other services learn about changes only from committed events.

Amendment (14 Nov 2026, receipts): a receipt of cheques and notes (`ReceiptUseCases.RecordInstrumentsAsync`) creates the receipt
and the new instruments on it in one transaction — the design document's reason for putting Receipts and Instruments in one
service (section 5.1). Only new aggregates are created; none that already exists is changed, so there is no lost-update risk.
The alternative (save the receipt, then create the instruments from its event) would show a receipt without its cheques for a
while and needs a compensating step when a cheque is refused, which is the MVC failure this ADR removes. Any later change to an
instrument stays its own command.

Amendment (15 Nov 2026, replacement of a received cheque, owner's item 14 (d)): the cheque receipt of the new cheques, the new
instruments and the replaced cheque («تعویض شده») are saved in one transaction (`ReceiptUseCases.ReplaceAsync`). The replaced cheque is
an existing aggregate, saved with its version check, so a concurrent step on it makes the whole replacement fail and nothing is left
half-done; doing it in two commands would leave new cheques with the old one still «نزد صندوق».

Amendment (29 Nov 2026, payment sheets): a payment sheet («برگ پرداخت», `PaymentUseCases`) is saved in one transaction with the new cheques
or notes it issues and the cheque books whose sheets it takes (each loaded `FOR UPDATE` and saved with its version check; a sheet may take
cheques from several books). Only the books are existing aggregates, and they are locked, so two sheets never take the same cheque. The
payment is then recorded on the request in requests-svc over its API, as for an endorsed cheque (answer to Q36); its key is
`payment:{sheet id}` and the sheet's id is derived from the command's idempotency key, so a command retried after requests-svc answered
records the same payment, which requests-svc does not count twice. If requests-svc refuses, the local transaction is rolled back and nothing
is left: no sheet, no cheque, no sheet taken from a book.

Amendment (29 Nov 2026, petty cash top-up): the top-up request of a recorded petty cash statement is registered in requests-svc over its API
inside the command that links it to the statement (`PettyCashUseCases.RequestReplenishmentAsync`). The call carries the idempotency key
`cashflow-replenish:{statement id}`, so a command retried after requests-svc answered gets the same request back instead of a second one.
