# Instrument lifecycle (cheques, notes, instalments)

> Farsi version: [instrument-lifecycle.fa.md](instrument-lifecycle.fa.md). Keep both in step when either changes.

Source of truth in code: `src/Services/Cashflow/Treasury.Cashflow.Domain/Instruments/InstrumentLifecycle.cs`.
Old program: dbo.Checks in the shared `Cashnajoo86` database, status in `Stcode` plus flags; forms of `Lcash.mdb` named below.

## Received (old Dp = 1)

| Old | New state | Reached by | From | Old form | Kinds |
|---|---|---|---|---|---|
| 11 | InCashDesk | Receive | — | D_Check | all |
| 12 | DepositedForCollection | DepositForCollection (needs collection account) | a cheque: SayadRegistered (rule N3; in the old data: InCashDesk); an ordinary promissory note: InCashDesk (a note is not in Sayad) | D_Check_Vag_m; owner, 16 and 18 Nov 2026 | ordinary and bank cheque; ordinary promissory note (owner, 16 Nov 2026) |
| 13 | Cleared | RecordCleared | DepositedForCollection | D_Check_vos_m | all |
| 14 | Bounced | RecordBounced | DepositedForCollection | D_Check_vos_m, Checkbacked | all |
| 15 | ReturnedToIssuer | ReturnToIssuer | InCashDesk | D_Check_Od_m | all |
| 16 | Endorsed | Endorse («خرج سفته»: receiver تفصیل, payment purpose group, purpose) | InCashDesk | D_Check_Kh_m (in the old data also cheques) | ordinary promissory note only (owner, 16 Nov 2026); **a cheque is transferred from SayadRegistered** (owner, 19 Nov 2026) |
| 16 | Endorsed (ثبت انتقال شد / خرج چک شد) | Endorse («ثبت انتقال (خرج چک)»: the approved payment request written for the cheque, tracking code of the transfer in Sayad) | SayadRegistered | owner, 19 Nov 2026; D_Check_Kh_m | ordinary and bank cheque |
| — | ReturnedFromBank (عودت شده از بانک) | ReturnFromBank | DepositedForCollection | owner's item 14 (c) | all |
| 12 | DepositedForCollection | DepositForCollection again | ReturnedFromBank | owner's item 14, Q33 | ordinary and bank cheque; ordinary promissory note (owner, 16 Nov 2026) |
| 14 | Bounced | RecordBounced (bounce notice no. required; its date is the step's date) | DepositedForCollection, ReturnedFromBank | owner's item 14 (e), Q33 | all |
| 14 | Bounced | RecordEndorsementReturned (bounce notice no.) | Endorsed | owner's item 14 (h) | all |
| 15 | ReturnedToIssuer | ReturnToIssuer | ReturnedFromBank | manual | all |
| — | Replaced (تعویض چک) | Replace (on a cheque receipt of the new cheques, same payer) | **Cancelled only** (owner's answer to Q62, 19 Nov 2026: cancelled first, for internal control; until then also InCashDesk, SayadRegistered, ReturnedFromBank, Bounced, InLegal) | owner's item 14 (d), Q31; answer to Q62 | not guarantee |
| — | Cancelled (ابطال شده) | Cancel (management's order no. and date, reason) | InCashDesk, ReturnedFromBank, Bounced, InLegal — **not SayadRegistered** (owner's report no. 6, item 19, 19 Nov 2026: a cheque in the cash desk that is registered in Sayad is not cancelled; `Instrument.SayadRegisteredNotCancelled`) | owner's item 14 (f), Q30; report no. 6, item 19 | all |
| — | SayadRegistered (ثبت صیادی شد; for a «چک تضمین شده صیاد»: کنترل چک در صیاد انجام شد) | RegisterSayad (date; tracking no. of the registration, optional). For a «چک تضمین شده صیاد» (BankCheque) the same step is named «کنترل چک در صیاد»: its bank registered it in Sayad, the company checks it there (owner's report no. 6, item 18) | InCashDesk | owner, 18 Nov 2026; report no. 6, item 18 | cheques |
| 15 | ReturnedToIssuer | the other step of a cheque in the cash desk (ReturnToIssuer) | SayadRegistered | owner, 18 Nov 2026 | as from InCashDesk |
| 14 + GoInlaw | InLegal (اقدام حقوقی) | SendToLegal (date and description of the action, on the screen «اقدام حقوقی»; scans attached afterwards) | Bounced | owner, 18 Nov 2026 | all |
| — | InLegal (اقدام حقوقی) | SendToLegal: guarantee cheques and guarantee notes; ordinary cheques as the exceptional case | InCashDesk, SayadRegistered | owner's answer to Q38 and 18 Nov 2026 | cheques and guarantee notes (not an ordinary note that has not bounced) |
| — | InCashDesk (نزد صندوق) | ReturnFromLegal (the cheque became collectable: back to the cash desk, then like a new cheque) | InLegal | owner's answer to Q38 (2), 18 Nov 2026 | all |

Owner's item 14 (15 Nov 2026) and his answers Q30–Q35: `docs/domain/received-cheque-steps.md`. Bounced and Endorsed are no longer final.
The bank's paper called "bounce notice" in this file and in the code is «گواهی عدم پرداخت» (certificate of non-payment) on the screens
(owner, 18 Nov 2026); the legal action keeps its number, date and tracking code.

Latest status as the owner described it on 18 Nov 2026 (`received-cheque-steps.md`, section 5): a cheque registered in Sayad stays in
the cash desk, so every step of «نزد صندوق» stays open; a bounced cheque handed to the lawyer can still be cancelled (and, once cancelled, replaced: answer to Q62).
**«سررسید چک» is not a state**: it is a mark on a post-dated cheque (due after the day it was received) that is still in the cash
desk or at the bank on or after its due date (`ReceivedChequeStatus.HasReachedDueDate`); no step is recorded for it.

**Promissory notes (owner, 16 Nov 2026: «مراحل سفته پس از دریافت شامل واگذاری به بانک، وصول، استرداد، خرج سفته (ظهرنویسی و انتقال به غیر) و …»).** A received note follows the same states and steps as a received cheque, with other kinds allowed: an **ordinary** note (`PromissoryNote`) may now be deposited at the bank and endorsed (old rule R3 allowed ordinary and bank cheques only). **A note is not in the Sayad system**: the step «ثبت صیادی» is for cheques only, so rule N3 (18 Nov 2026) does not hold a note back and an ordinary note goes to the bank straight from the cash desk — the one line of the table where a note and a cheque start from different states. A **guarantee or trust** note (`GuaranteeNote`) is only handed back («استرداد», ReturnToIssuer) or cancelled, or gets a legal action; a protested ordinary note may get a legal action too (owner, 18 Nov 2026). For a note the bounce is its protest («واخواست», with the protest's number), the return to the payer is «استرداد به متعهد», and an endorsement has no Sayad transfer. A note payable on demand has no due date, so rule N2 does not hold it back. Screen: «عملیات سفته‌های دریافتی». Confirmed by the owner's answers to QN13–QN16; converting a guarantee note to an ordinary one and replacing a note are not needed.

**Transfer cheques (owner's report no. 7, 20 Nov 2026: «نقل و انتقال بین بانکی»; his answers to Q79 and Q81, 21 Nov 2026).** A cheque
the company issues from one of its own bank accounts to move money to another of its accounts is recorded twice: as an **issued** cheque
on the payment side («انتقال دهنده»: PrepareIssue and Issue in one command, on a sheet of the source account's cheque book, with its
Sayad ID) and, with one button, as a **received** cheque «نزد صندوق» on the receipts side («انتقال گیرنده»; it names its transfer
instead of a receipt and its drawer is the source account). **«ثبت صیادی پرداخت»** — the payer's registration in Sayad, «پرداخت ثبت
صیاد شد» — is kept on the transfer: ticked as the cheque is issued, or recorded later.
The received cheque follows the table above, but **only these steps are open on the cheque screens** (`Instrument.TransferChequeSteps`,
refusal `Instrument.NotForTransferCheque`): RegisterSayad («دریافت ثبت صیاد شد», still required before the bank, N3, and possible only
after the payer's registration: `Transfer.PayerSayadRequired`), DepositForCollection — **only at the destination account of its
transfer** (`Instrument.TransferChequeOtherAccount`) —, RecordCleared and ReturnFromBank (then a new deposit). RecordBounced,
ReturnToIssuer, Replace, SendToLegal and Endorse are closed: they settle with an outside payer; there is **no replacement** (answer to
Q79: a new transfer is a new, independent cheque). **Cancel** is recorded through the transfer only («ابطال چک»,
`BankTransfer.CancelCheque`), **while the cheque is not registered in Sayad** (`Transfer.SayadRegisteredNotCancelled` afterwards, as
report no. 6, item 19, says for received cheques): the received cheque goes InCashDesk → Cancelled without an order of management,
the issued one Issued → Cancelled, and the sheet is void. No line of the table changed.
On the issued cheque the steps follow the transfer too, never the cheque screens (`Transfer.IssuedChequeFollowsTransfer`):
**RecordMatured** («ثبت سررسید» of a post-dated cheque, on or after its due date; answer to Q81) and, when the received cheque is
cleared, RecordPaidByBank in the same command (which records the maturity too, if it was not recorded), finishing the transfer. A
transfer deleted before its cheque is on the receipts side removes the issued cheque and frees its sheet (`ChequeBook.Release`).

## Issued (old Dp = 2)

| Old | New state | Reached by | From | Old form |
|---|---|---|---|---|
| 20 | BeingIssued | PrepareIssue (approved payment) | — | Porder |
| 21 | Issued | Issue (reserves a sheet of the cheque book) | BeingIssued | Check_Print_single |
| 22 | Delivered | Deliver (a cheque must be ticked «ثبت صیادی شد» first) | Issued | Check_deliv_m |
| 26 | Cancelled | Cancel (needs reason) | BeingIssued, Issued | Check_Print_single |
| 21/22 + Vos, RegVos | PaidByBank | RecordPaidByBank | Issued, Delivered | Check_p_vos_m |
| 21/22 + Backed, RegVos | BouncedAtBank | RecordBouncedAtBank | Issued, Delivered | Check_p_vos_m |
| Ctocash | (same state, IsMatured) | RecordMatured — post-dated items only, once | Issued, Delivered | Check_longtocash_m |

## Kinds (old Checktype)

| Old | Received | Issued |
|---|---|---|
| 0 | OrdinaryCheque (چک عادی) | OrdinaryCheque (چک نقدی) |
| 1 | GuaranteeCheque (چک انتظامی) | GuaranteeCheque |
| 2 | BankCheque (چک رمزدار/بانکی in the old program; **«چک تضمین شده صیاد»** on the screens since the owner's report no. 6, item 18) | PostDatedCheque (چک مدت دار) |
| 3 | Instalment | Instalment |
| 4 | PromissoryNote | PromissoryNote |
| 5 | Other | Other |
| 6 | GuaranteeNote | GuaranteeNote |
| 9 | — | cash payment: not an instrument (Q8) |

## Dates of each step in the old data (used by the migration)
Received: D1 receipt, D3 sent for collection / returned / endorsed, D4 collected or bounced. A bounced cheque with the flag `GoInlaw`
is migrated as «اقدام حقوقی» (InLegal); the old program kept no date for it, so the step takes the date of the bounce.
Issued: D1 issue, D2 delivery (or cancellation), D3 maturity reclassification, D4 paid or returned by our bank.

Every step belongs to the fiscal year in which it happens; the instrument belongs to the year it was created in (doc 7.4).

## Date rules for new operations
- **N1** (new, Q6): a step may not be dated before the previous step of the same instrument.
- **N3** (CEO, 18 Nov 2026): **«ثبت صیادی» is required**: a cheque is deposited at the bank only after it is registered in Sayad
  (`Instrument.SayadRegistrationRequired`). A cheque the bank gave back was registered before its first deposit and is deposited
  again without a new registration. Not in the old program, which sent a cheque straight from the cash desk (D_Check_Vag_m);
  migrated history is kept as recorded (`LEGACY_TRANSITIONS` in the migration tool, outside the table the two copies share).
- **N2** (CEO, 10 Nov 2026): a received cheque cannot be **cleared** before its due date (`Instrument.ClearedBeforeDueDate`). Depositing it for collection before the due date stays allowed. Not in the old program. Migrated history that breaks it is kept as recorded and listed in the warnings report. The same applies to **bounces** (`Instrument.BouncedBeforeDueDate`; answer to Q11, 10 Nov 2026).

## «ثبت صیادی شد» (owner, 15 and 18 Nov 2026)
Every cheque is recorded in the banks' Sayad system before it goes to the bank or to its beneficiary. The two sides are built differently, each as the owner last described it:
- **Received cheque**, current or post-dated (owner, 18 Nov 2026, rule N3): «ثبت صیادی» is **a step of its own** (`RegisterSayad`) with the status «ثبت صیادی شد» (`SayadRegistered`), recorded with its date; the cheque stays in the cash desk. `DepositForCollection` starts from that status only (`Instrument.SayadRegistrationRequired`). Only the deposit waits for it: an endorsement does not (answer to QS1). The first description (15 Nov) made it a tick on the cheque; the step replaced the tick.
- **Issued cheque** (owner, 15 Nov 2026): a **tick**, not a state and not a step (the table of transitions is unchanged, no voucher). No `Deliver` before the tick (`Instrument.SayadNotRegistered`); the step is not offered until then. The tick is possible once the cheque has its number (state Issued), keeps the computer's date and time and the user, and can be removed only while the cheque is not yet delivered (answer to QS2). Its tick box comes with the payment form (Phase E). The tick is refused on a received cheque (`Instrument.SayadRegistrationIsAStep`).
- Only cheques (ordinary, guarantee, bank, post-dated); notes and instalments are not in Sayad. An ordinary promissory note therefore goes to the bank straight from the cash desk.
- Not in the old program (`Lcash.mdb` is older than Sayad). Old cheques that went to the bank are migrated with their own history. No cheque is marked as registered automatically; whether cheques already in the cash desk at go-live should count as registered is open (QS4 in `open-questions.md`).

