# Received cheques after receipt: steps, confirmation and vouchers

> Farsi version: [received-cheque-steps.fa.md](received-cheque-steps.fa.md). Keep both in step when either changes.

Owner's item 14 (15 Nov 2026): for each state of a received cheque after it is received and recorded, the step is recorded and
confirmed, its accounting voucher is made, and the cheque's latest state is updated, "with a mechanism you propose". States named
by the owner: (a) deposit at the bank for collection, (b) collected by the bank, after the treasurer checks the bank statement,
(c) returned to the company by the bank, (d) replacement of a returned cheque by a new one, (e) bounce with the bank's bounce notice
number and date, (f) cancellation in any state by management's order, done by the treasurer, (g) endorsement (خرج چک) to pay the
company's debts, (h) return of an endorsed cheque. The old program had one form per step (manual: «ثبت وصول / برگشت / عودت
چک‌های واگذاری», «خرج چک‌های دریافتی», «عودت چک نزد صندوق», «ابطال»).

Status: **built** (15 Nov 2026) with the owner's answers to Q30–Q35 (`open-questions.md`): cancellation by the treasurer with
management's order number and date (Q30); replacement cheques may differ in amount and number (Q31); endorsement to any تفصیل with the
Sayad tracking number (Q32); a cheque back from the bank can be deposited again or get its bounce notice (Q33); «اسناد واخواست شده»
(Q34); one voucher per cheque (Q35). An endorsement pays an approved payment request (Q36): the request's beneficiary receives the cheque; a returned endorsed cheque takes the payment back. Not built yet: undoing an
unconfirmed step. **Section 5** adds the owner's description of the latest status of 18 Nov 2026 («ثبت صیادی شد», «اقدام حقوقی», «سررسید چک»,
the «وضعیت» column of the receipts list), built the same day.

## 1. Mechanism

1. **One screen «عملیات چک‌های دریافتی»** (it replaces the current tab «واگذاری و وصول چک»), with one tab per place of the cheque,
   like the old program's forms: **نزد صندوق**, **نزد بانک**, **عودت از بانک، برگشتی و اقدام حقوقی**, **خرج‌شده**. Each tab lists its cheques by due
   date with search; the user ticks cheques and chooses one of the steps allowed there, enters the step's fields and records it.
2. **Recording** a step changes the cheque's **latest state** at once and writes it in the cheque's history (date, user, fields).
   A step can only follow the allowed order (table below); its date is not before the previous step (rule N1).
3. **Confirming:** each step makes its **voucher**, shown as a draft under the step. The treasurer checks it (for "collected":
   against the bank statement) and presses **«تایید سند»**. The confirmed voucher is kept unchanged and later sent to the
   accounting system (Phase F).
4. **Cancellation** (f): the treasurer cancels the cheque and types the **number and date of management's order** and the reason
   (answer to Q30); the order cannot be dated after the cancellation.
5. **A cheque card («کارت چک»):** opening a cheque shows its whole history, its latest state and every voucher with its state.

## 2. States and allowed steps

| Latest state | Allowed next steps |
|---|---|
| نزد صندوق (in the cash desk) | ثبت صیادی (required before the deposit, rule N3) · (f) cancel · return to the payer · اقدام حقوقی (guarantee cheques and notes; ordinary cheques as the exceptional case, section 6). **Not transferred before «ثبت صیادی»** (owner, 19 Nov 2026; an ordinary promissory note, which has no Sayad registration, is still endorsed from here) |
| ثبت صیادی شد (registered in Sayad, still in the cash desk) — **18 Nov** | (a) deposit at the bank (only from here, rule N3) · (g) ثبت انتقال (خرج چک) (only from here, section 8) · (f) cancel · return to the payer · اقدام حقوقی (exceptional) |
| در جریان وصول (at the bank) | (b) collected · (c) returned to the company · (e) bounced |
| عودت چک از بانک (back from the bank, not collected) | (a) deposit again · (e) bounced (Q33) · (f) cancel · return to the payer (all confirmed by the owner, Q40) |
| برگشت چک (bounced, with notice no. and date) | اقدام حقوقی (its own screen, section 6) · (f) cancel |
| اقدام حقوقی (with the company's lawyer) — **18 Nov** | تحویل به صندوق (the cheque became collectable; then like a new cheque) · (f) cancel · scans of the action added or removed |
| ثبت انتقال شد (خرج چک شد) (transferred / endorsed; a note: «خرج شده») — **19 Nov** | (h) returned by the endorsee → **برگشت چک** |
| ابطال شده (cancelled) — **19 Nov** | (d) replace: the replacement cheque is received «نزد صندوق» (not for guarantee cheques). A cheque is replaced **only from here** (owner's answer to Q62, section 9) |
| وصول چک · تعویض چک · عودت از صندوق | none (final) |

Guarantee cheques are not deposited or endorsed (rule R3); they can be cancelled or returned.

## 3. Fields and vouchers of each step

Accounts in «» are the fixed accounts of «شابلون اسناد خزانه داری»; "payer" is the تفصیل of the cheque's payer, "bank" the تفصیل
of the company bank account.

| Step | Fields | Debit | Credit | Source |
|---|---|---|---|---|
| (a) deposit | bank account, deposit slip no., date | «چک‌های در جریان وصول» · bank | «اسناد نزد صندوق» · payer | owner's table — built |
| (b) collected | date (after checking the statement), reference | bank account's معین · bank | «چک‌های در جریان وصول» · bank | owner's table — built |
| (c) returned to the company | date, bank's note | «اسناد نزد صندوق» · payer | «چک‌های در جریان وصول» · bank | owner's table «عودت چک واگذاری توسط بانک» |
| (e) bounced | **bounce notice no. and date** (required; on screens «گواهی عدم پرداخت»), its tracking code (optional), reason | «اسناد واخواست شده» · payer | «چک‌های در جریان وصول» · bank (from «عودت شده»: «اسناد نزد صندوق») | owner's table «برگشت چک واگذاری توسط بانک» (account name corrected by the owner, Q34) |
| (d) replaced — **only a cancelled cheque, since 19 Nov** (section 9) | the new cheque(s) of the same payer (as on the cheque receipt form, which opens with the old cheque's purpose group, purpose, department, amount and currency) | «اسناد نزد صندوق» · payer (new cheque) | «مطالبات سوخت شده» · payer (the old cheque, which its cancellation moved there); a difference in amount goes to the purpose group · payer | Q31; owner's answers to Q62 and Q64 (confirmed 20 Nov 2026) |
| (f) cancelled — also the first step of a replacement | management's order no. and date, date, reason; the tick «اصل چک ممهور به مهر ابطال شد» (the user and the computer's date and time are kept beside it; answer to Q62) | new fixed account «مطالبات سوخت شده» · payer (guarantee: «طرف حساب انتظامی») | where the cheque is: «اسناد نزد صندوق» or «اسناد واخواست شده» (guarantee: «چک انتظامی به نفع شرکت») | owner's table «ابطال چک دریافتنی نزد صندوق» |
| (g) ثبت انتقال (خرج چک) | the approved payment request of the kind «ثبت انتقال (خرج چک)» written for the cheque (its beneficiary, payment purpose group and purpose), tracking code of the transfer in Sayad (required); section 8 | payment purpose group's account · endorsee | «اسناد نزد صندوق» · payer | manual: «خرج چک: بد بستانکاران / حساب‌های پرداختنی» (Q32) |
| (h) endorsement returned | bounce notice no. and date | «اسناد واخواست شده» · payer | the account debited at (g) · endorsee | owner's table «عودت چک‌های خرج شده … (پس از برگشت)» |
| عودت از صندوق (return to the payer) — **18 Nov** | date, note | the account the cheque's receipt credited (its purpose group's account) · payer (guarantee: «طرف حساب انتظامی») | «اسناد نزد صندوق» · payer (guarantee: «چک انتظامی به نفع شرکت») | owner's table «عودت چک‌های نزد صندوق: بدهکاران یا ...»; confirmed by the owner (Q41) |
| ثبت صیادی — **18 Nov** | date, tracking no. of the registration (optional) | no voucher: only the latest status changes (owner's answer to Q37) | | owner, 18 Nov 2026 |
| اقدام حقوقی — **18 Nov** | date of the action and its description (both required); number, date and tracking code of the certificate of non-payment («گواهی عدم پرداخت»); scans of its papers | new fixed account «اسناد واخواست شده حقوقی شده» · payer (guarantee: new fixed account «اسناد تضمینی حقوقی شده به نفع شرکت») | «اسناد واخواست شده» · payer (a cheque still in the cash desk: «اسناد نزد صندوق»; guarantee: «چک انتظامی به نفع شرکت») | owner's answers to Q38 and Q42, 18 Nov 2026 |
| تحویل به صندوق پس از اقدام حقوقی — **18 Nov** | date, note | «اسناد نزد صندوق» · payer (guarantee: «چک انتظامی به نفع شرکت») | «اسناد واخواست شده حقوقی شده» · payer (guarantee: «اسناد تضمینی حقوقی شده به نفع شرکت») | owner's answers to Q38 (2) and Q43, 18 Nov 2026 |

One voucher per step and cheque (answer to Q35), also when several cheques are deposited on one slip.

## 4. What changes in the code (for the reviewer)

- `InstrumentLifecycle`: new states `ReturnedFromBank`, `Replaced` and `Cancelled` for received cheques; new actions
  `ReturnFromBank`, `Replace`, `RecordEndorsementReturned`, and `Cancel` for received cheques (`Instrument.CancelReceived`); the
  migration copy (`legacy_mapping.py`) and `instrument-lifecycle.md` follow. `Bounced` and `Endorsed` are no longer final.
- Schema 031: `instrument_event.details` (jsonb), `receipt.replaced_instrument_id`, the new states and the fixed account `BadDebts`.
- The history entry keeps the bank account of each deposit (a cheque can be deposited again at another account), so every step's
  voucher keeps its own bank.
- Replacement saves the old cheque and the new cheque(s) with a cheque receipt in one transaction (as receipts already do, ADR 0002
  amendment).

## 5. Latest status of a received cheque (owner, 18 Nov 2026)

The owner described the field «وضعیت» (it means the **latest** status) and asked for it in the last column of the receipts list and
in every part of the system. His statuses, in his words, and what the system does:

| Status (as shown) | The owner's meaning | In the system |
|---|---|---|
| نزد صندوق | the cheque is received and recorded | state after the receipt |
| ثبت صیادی شد | the cheque is registered in the banks' Sayad system | **new** step «ثبت صیادی» on a cheque in the cash desk; the cheque stays in the cash desk. **Required before the deposit at the bank** (rule N3, owner 18 Nov 2026) |
| در جریان وصول | deposited at the bank for collection | step «واگذاری به بانک» |
| وصول چک | collected by the bank at the due date, into the company's account | step «وصول چک» (not before the due date, rule N2) |
| عودت از صندوق | a cheque in the cash desk is given back to its owner | step «عودت از صندوق»; **now with its voucher** |
| عودت چک از بانک | the bank gives the cheque back without a bounce notice; it goes back to the cash desk | step «عودت چک از بانک» |
| برگشت چک | the bank issues its bounce notice | step «برگشت چک» with the notice's number and date; from the bank or after «عودت چک از بانک» |
| اقدام حقوقی | the bounced cheque is handed to the company's lawyer | **new** step on a bounced cheque, recorded on its own screen «اقدام حقوقی» (section 6) |
| تعویض چک | from «نزد صندوق», «برگشت چک» or «اقدام حقوقی» the cheque goes back to its owner and a new cheque is received | step «تعویض چک» (a cheque receipt of the new cheques); **now also from «اقدام حقوقی»**. *Since 19 Nov 2026 the cheque is cancelled first and replaced from «ابطال شده» (section 9).* |
| سررسید چک | a post-dated cheque in the cash desk or at the bank has reached its due date | **new** mark, shown automatically beside the status, with what the cheque waits for |

- **«سررسید چک»** is shown from the day of the due date on a post-dated cheque (due after the day it was received) that is «نزد صندوق»,
  «ثبت صیادی شد» or «در جریان وصول». At the bank it waits for «وصول چک», «عودت چک از بانک» or «برگشت چک»; in the cash desk for
  «واگذاری به بانک» or «تعویض چک». Nothing is recorded for it; the screen «عملیات چک‌های دریافتی» can list only these cheques.
- **Receipts list:** the last column «وضعیت» shows, for a cheque receipt, the latest status of its cheques (with the number of sheets
  when they differ, and the mark «سررسید چک»); for a cash or bank receipt «ثبت شده» or «ابطال شده». The list can be searched by status.
- **One list of names** (`frontend/packages/ui-kit/src/chequeStatus.ts`) serves the receipts list, the opened receipt, the screen
  «عملیات چک‌های دریافتی» and the cheque card, so a cheque is called the same everywhere. «خرج شده» and «ابطال شده» (item 14) stay.
- **Vouchers:** every step that moves an account has its voucher (table in section 3). The return to the payer got its voucher
  (the owner's table «عودت چک‌های نزد صندوق»; debit confirmed by the owner, Q41). The legal action has its voucher with the new
  template account «اسناد واخواست شده حقوقی شده» (answer to Q38). «ثبت صیادی» and «سررسید چک» have no voucher: the latest status
  changes, or the mark is shown, and that is enough (answers to Q37 and Q39).
- A cheque back from the bank keeps all five steps: return to its owner, bounce, deposit again (Q33), replacement and cancellation
  (the owner's answer to Q40: "all three stay").
- Code: states `SayadRegistered`, `InLegal`; steps `RegisterSayad`, `SendToLegal`; `ReceivedChequeStatus.HasReachedDueDate`; schema
  033; the migration maps the old flag `GoInlaw` to «اقدام حقوقی».

## 6. The screen «اقدام حقوقی» (owner, 18 Nov 2026)

The owner asked for a screen of its own for the legal action, and for the name «اقدام حقوقی» "as before" for this status. It is the
sixth tab of «دریافت‌ها»; the button «اقدام حقوقی» on a bounced cheque's row of «عملیات چک‌های دریافتی» opens it with that cheque.

1. The cheque is chosen from **a list box of the bounced cheques** (searched by number, bank or payer).
2. **Its particulars are shown**: number, Sayad ID, bank and branch, account number and holder, payer, amount, purpose, date received,
   due date, the bank's bounce notice (number and date), the reason of the bounce and the account it was deposited at.
3. **«تاریخ اقدام»** and **«شرح اقدام حقوقی»** are entered (both required; `Instrument.LegalActionDescriptionRequired`). The date is
   not before the bounce (rule N1).
4. **«اسکن ضمائم اقدام حقوقی»**: PDF, JPG or PNG files, at most 5 MB each and 20 a cheque (the limits of a payment request's scans).
5. «ثبت اقدام حقوقی» records the step: the cheque's latest status becomes **«اقدام حقوقی»** everywhere, then the scans are stored.
   A scan that is refused (wrong type, too large) is named in the message; the action itself stays recorded.

Below the form the cheques in legal action are listed with the date and description of their action; opening one shows its scans,
which can be opened, added to and removed while the cheque is in legal action. Replacement and cancellation of such a cheque stay on
«عملیات چک‌های دریافتی». The lawyer's name and case number of the first version are gone: the description carries them.

Code: `Instrument.SendToLegal(date, user, description)`; the scans are `InstrumentAttachment` (its own small aggregate, one command
per file, kept in `cashflow.instrument_file`, schema 034, partitioned by the fiscal year the scan is added in);
`LegalActionUseCases`; `frontend/remotes/receipts/src/LegalAction.vue`.

**Voucher (owner's answer to Q38, 18 Nov 2026):** Dr «اسناد واخواست شده حقوقی شده» / Cr «اسناد واخواست شده», the payer's تفصیل on both
sides. The account is a new line of «شابلون اسناد خزانه داری» (`FixedAccount.ProtestedChequesInLegal`, schema 035); the voucher is
shown under the opened cheque on this screen with «تایید سند» and cannot be confirmed before the account is set. "If, unlikely as it
is, legal action is taken on a cheque that is «نزد صندوق»", the credit is «اسناد نزد صندوق»: a tick box on the screen adds the
cheques still in the cash desk (also those registered in Sayad; not guarantee cheques or notes) to the list box. From then on the
cheque is in «اسناد واخواست شده حقوقی شده», so its replacement or cancellation credits that account (confirmed by the owner).

**After the legal action (owner's answer to Q38 (2)):** "if the cheque or note becomes collectable during the legal action or at its
end, it is handed to the cash desk at the start of the cycle («نزد صندوق») and from there treated like a new cheque; or it is replaced
or cancelled". The step «تحویل به صندوق (قابل وصول)» is on the opened cheque of this screen (and on its row of the steps screen): the
latest status becomes «نزد صندوق» again and the cheque goes through «ثبت صیادی», the deposit and so on. Its voucher takes the cheque
out of the legal account: Dr «اسناد نزد صندوق» / Cr «اسناد واخواست شده حقوقی شده» (confirmed by the owner, Q43). The scans stay with
the cheque.

**«گواهی عدم پرداخت» (owner, 18 Nov 2026):** the bank's paper is called so on every screen and in the voucher texts (in the code and in
this English file: bounce notice). The legal-action screen has its **number, date and tracking code**; number and date are filled
from the bounce and can be corrected. **For a bounced ordinary cheque or note the three are required**
(`Instrument.NonPaymentCertificateRequired`, owner 18 Nov 2026); for a guarantee item, or the exceptional cheque taken to law from the
cash desk, which has no certificate, they stay optional. The step «برگشت چک» (and the return of an endorsed cheque) also takes the
**tracking code** of the certificate, optional there, so the legal-action screen finds it filled.

**Guarantee cheques, guarantee notes and bounced notes (owner, 18 Nov 2026)** may get legal action too. The list box therefore holds
the bounced cheques and notes and the guarantee cheques and notes in the cash desk; ordinary cheques in the cash desk appear only with
the exceptional-case tick. A guarantee cheque or note is kept in the memorandum accounts; its legal action (owner's answer to Q42)
credits «اسناد تضمینی به نفع شرکت» (the template's «چک انتظامی به نفع شرکت») and debits the new template account «اسناد تضمینی حقوقی
شده به نفع شرکت» (`FixedAccount.GuaranteeChequesInLegal`). A bounced note is credited out of «اسناد واخواست شده» like a cheque.

## 7. The receipt screens (owner, 18 Nov 2026)

- **Button «فهرست دریافت‌ها» on every receipt screen**: under each receipt form (cheques, cash, direct bank deposits) and under the
  cheque screens (steps, legal action) the button opens the receipts of that screen's kind for the fiscal year in use, **newest
  first**, with the latest status of each, in a box that scrolls in the free space under the form; the list can be searched (direct
  deposits also by kind of deposit) and **printed** (the rows shown, A4 landscape, with the total). The cheque screens show the cheque
  receipts. `frontend/remotes/receipts/src/ReceiptsPanel.vue`.
- **Switching the tab of «عملیات چک‌های دریافتی»** closes the cheque card, the step being entered and the ticks of the tab left behind
  (the card of a cheque at the bank used to stay on the screen after switching to «نزد صندوق»).
- **Kinds of a direct deposit** («نوع واریز», to be chosen, no default): حواله پایا با شماره شبا، حواله ساتنا با شماره شبا، انتقال داخلی حساب
  به حساب، واریز نقدی در شعبه، کارت به کارت (only when the bank account has a bank card)، واریز به درگاه پرداخت متصل به حساب شرکت. Paya
  and Satna are recorded with the Sheba the transfer came from (IR and 24 digits, check digits verified). Kept besides, as the owner confirmed (Q44): «کارتخوان
  (POS)» of 14 Nov; the Sheba is the payer's (Q45); the old combined «حواله / انتقال» is shown on earlier receipts and no longer chosen. Schema 036.
- **«خارج از مرکز»** on the cheque receipt form is ticked by the system: when the city of the cheque's bank is not the city of the
  company's legal address (Basic Information → «مشخصات شرکت»: name, address, legal address with its city and postal code; schema 037),
  the cheque is out of town. The screen ticks it as soon as the city is chosen and cashflow-svc decides it again when the receipt is
  saved (`ReceivedInstrumentDetails.WithOutOfTownFor`). Without a city on the cheque, or before the company's city is entered, the
  user's own tick stays. Which city is the company's centre is asked in Q46.
- **«نوع حساب تفصیل»** before the payer of the three receipt forms: every type of تفصیل account of the accounting system, customers and
  persons and companies first (answer to QF1, 30 Nov 2026: any type may pay; until then only those, Q22). Choosing a type fills the payer
  list with the accounts of that type, to pick directly or to search within; «همهٔ انواع» shows them all. Other screens: Q47.

## 8. «ثبت انتقال (خرج چک)» (owner, 19 Nov 2026)

The owner described how the traditional «خرج چک» is done in the Sayad system, where it is called «ثبت انتقال», and the steps in treasury:

1. **The cheque is first registered in Sayad.** Only a cheque whose latest status is «ثبت صیادی شد» is transferred
   (`Instrument.TransferNeedsSayadRegistration`); the old program endorsed straight from the cash desk (D_Check_Kh_m). In the
   lifecycle table the step «نزد صندوق → خرج» stays for ordinary promissory notes only.
2. **A payment request for the transfer of that cheque** to the person or company is issued and approved. The request form has
   the new payment method **«ثبت انتقال (خرج چک)»**: in place of «پرداخت از حساب بانکی» the cheque is chosen from the cheques that
   are «ثبت صیادی شد», and its **number, due date and the name of who gave it** («نام واگذارنده چک») are shown. **The amount of the
   request is the amount of the cheque** (`PaymentRequest.ChequeAmount`; the amount and currency boxes follow the cheque). A cheque is
   on one registered or approved request at a time (`PaymentRequest.ChequeOnAnotherRequest`, Q58).
3. **The transfer is done in Sayad on the strength of the approved request**, and recorded on «عملیات چک‌های دریافتی»: the step
   «ثبت انتقال (خرج چک)» on the cheque's row offers the request written for that cheque (another request is refused,
   `Instrument.PaymentRequestNotForThisCheque`), asks the date and the **tracking code of the transfer in Sayad** (required) and gives
   the cheque the new status **«ثبت انتقال شد (خرج چک شد)»**. The request becomes «پرداخت شده». When the receiver brings the cheque
   back bounced, the step «برگشت خرج» is as before: the cheque is «برگشت چک» again and the request is to be paid again.
4. **Voucher**, added to the template table (`posting-rules.md`): Dr the payment purpose group's account · receiver / Cr «اسناد
   نزد صندوق / اسناد دریافتنی» · who gave the cheque; named «ثبت انتقال چک (خرج چک)»; confirmed by the treasurer on the cheque card
   (accounts confirmed by the owner the same day, answer to Q53).
5. **Payment sheet «برگ پرداخت – رسید واگذاری چک»**: printed from the cheque card or the row of the tab «ثبت انتقال شده (خرج‌شده)».
   It starts with the company's name and logo and shows the request's number, the date of the transfer, the cheque's **Sayad number,
   series and number, bank, account number, due date, amount (figures and words), owner** (the account holder when the cheque is
   someone else's, otherwise who gave it) and who gave it to the company, the receiver, the purpose and the Sayad tracking code, the
   sentence **«چک جهت وصول بابت بدهی تحویل می‌شود.»**, two signature boxes (who hands the cheque over, who receives it) and, at the
   foot, the owner's text: «چک با مشخصات بالا پس از ثبت و تایید انتقال در سامانه صیاد بابت بدهی شرکت واگذار شد. تسویه بدهی به میزان وجه
   وصول شده از چک خواهد بود و صرف تحویل و انتقال چک به معنای برائت ذمه از شرکت نیست.» The owner's answers to Q57 the same day: the sheet has **a serial number of its own** (from 1 each fiscal year, taken when the
   transfer is recorded; `Instrument.PaymentSheetNumberRequired`, schema 042) and is signed also by **the authorised signatories** of
   the rule «برگ پرداخت چک» — the transfer step lists them (compulsory ones ticked, optional ones to choose) and the sheet prints a
   signature box for each.
6. A **promissory note** has no Sayad system: «خرج سفته» stays as decided on 16 Nov 2026 (any approved request, no tracking code).

Code: `InstrumentLifecycle` (the cash-desk step for notes only), `Instrument.Endorse` and `Endorsement.RequestChequeId`;
requests-svc `PaymentMethod.ChequeTransfer`, `TransferCheque`, `IReceivedChequeLookup` (asks cashflow-svc; `Services:Cashflow`),
schema 041; screens `RequestForm.vue`, `ChequeOperations.vue`, `ChequeTransferSheet.vue`.

## 9. Owner's report no. 6 (18 Nov 2026) and his answers of 19 Nov: corrections, deletion, replacement, lists

**Correction of a receipt («ویرایش», items 2 and 6; answers to Q59 and Q60).** A saved receipt of any kind is opened again in its form —
«ویرایش» on its row of the list under the form, or on the opened receipt in «فهرست دریافت‌ها» — and saved back under its number, while its
voucher is not confirmed («تایید سند») and it is not cancelled. In the form a cheque can be corrected, added («ثبت چک بعدی») or removed
(«حذف ردیف») while it is as it was received: «نزد صندوق», no step recorded (`Instrument.IsAsReceived`). **A cheque on which a step was
recorded** — registered in Sayad, deposited, back in the cash desk after a legal action — **is shown locked and stays as it is; the other
cheques of the receipt are still corrected and removed.** The receipt's date and payer are written on the locked cheque too, so they stay
(`Receipt.FixedByMovedCheque`); purpose group, purpose, references and note can change. The receipt keeps its kind and its fiscal year.

**Deletion of a receipt («حذف», answers to Q59 and Q67).** Beside «ویرایش», at the same stage. A receipt recorded by mistake becomes
**«حذف شده»**: it stays in its place in the receipts lists on a light red ground with «حذف شده» written large (who deleted it and when is
shown on the opened receipt), its number is not given again, the cheques or notes on it are deleted and leave the cheque lists, and it
is left out of the totals. Not deleted: a cancelled receipt, a receipt with a locked cheque (take the other cheques off with
«ویرایش»), and the receipt of a replacement.

**Replacement (item 11; answer to Q62).** For internal control a cheque is **cancelled first** and only then replaced:
1. «ابطال» (red, before «تعویض چک» on the cheque's row, where «تعویض چک» is switched off until then): date, number and date of management's
   order, reason, and the tick «اصل چک ممهور به مهر ابطال شد»; the user and the computer's date and time are kept beside the tick. Its voucher:
   Dr «مطالبات سوخت شده» / Cr where the cheque is, also when the cheque is replaced afterwards.
2. The cheque is now on the tab «ابطال‌شده (قابل تعویض)». «تعویض چک» there opens the cheque receipt form with the old cheque's purpose group,
   purpose, department, references, amount and currency, all free to change; saving receives the replacement cheque «نزد صندوق» and marks
   the old one «تعویض چک». Its voucher (on the new receipt): Dr «اسناد نزد صندوق» / Cr «مطالبات سوخت شده», the difference to the purpose
   group (confirmed by the owner, Q64). A cheque that is not cancelled is refused with the words "cancel it first"
   (`Instrument.ReplaceNeedsCancellation`; the check the owner asked for, Q66).
A replacement recorded before 19 Nov keeps its history and its voucher. Q64–Q66 were answered on 20 Nov 2026: as built; the stamp tick
stays optional, management's order stays required, «مطالبات سوخت شده» is one account of the company.

**Purpose as the cheque's description (item 4).** The purpose of the receipt is written at the start of both lines of each cheque's
voucher and shown under the payer in the cheque lists and on the cheque card.

**Lists (items 8, 9, 10; answer to Q63).** The list under the screens reads the statuses again after every save and step, every 15 seconds
and when the window is seen again; «شماره رسید» finds one receipt; «چاپ» asks for «از تاریخ» and «تا تاریخ», filled from the rows listed —
under every receipt screen, on the tab «فهرست دریافت‌ها» (receipt date) and on the cheque and note steps screens (due date).

Code: `Receipt.Correct*`, `Receipt.Delete`, `Receipt.WhyNotCorrectable` / `WhyNotDeletable`, `Instrument.CorrectReceived` /
`RemoveFromReceipt`, `Instrument.CancelReceived` (stamp), `InstrumentLifecycle` (Cancelled → Replace), `ReceiptUseCases.Correct*Async` /
`DeleteAsync`, `ReceiptVouchers.ForReceipt` (replacement), schema 043; screens `ReceiptForm.vue`, `NoteReceiptForm.vue` (prop `edit`),
`ReceiptsPanel.vue`, `ReceiptList.vue`, `ChequeOperations.vue`, `PrintRange.vue`, ui-kit `AmountInput.vue`, `ComboInput.vue`.

## 10. Owner's report no. 6 as sent on 19 Nov 2026 (items 12–21): tabs, cheque card in the lists, printed receipts, «چک تضمین شده صیاد»

The report came again on 19 Nov 2026 with ten more items; items 1–11 are section 9.

**Order of the tabs (item 12).** «دریافت‌ها» opens with its tabs in the order the owner gave, by how often each is used: «دریافت چک»,
«عملیات چک‌های دریافتی», «دریافت نقدی», «واریز به بانک» (it was «واریز به حساب / کارتخوان»), «واریز به کارت بانک» (new), «دریافت سفته»,
«عملیات سفته‌های دریافتی», «اقدام حقوقی», and last, in a coloured box, **«فهرست جامع دریافت‌ها»**.
«واریز به کارت بانک» is for money a payer pays onto the bank card of one of the company's petty-cash holders, or onto a company bank card
that has no bank account. **Built with the owner's answers to Q68–Q70 (20 Nov 2026):** the card is chosen from the petty-cash holders'
cards (Basic Information → «تنخواه گردان‌ها», kept on a bank card) and the company's cards without a bank account (the new page
«کارت‌های بانک شرکت (بدون حساب بانکی)»); the money comes card to card, with a deposit slip or through the company's gateway; the voucher
is Dr the petty cash's account · holder (the money is added to that petty cash) or the company card's own معین · تفصیل / Cr the purpose
group · payer. The receipts have their own numbers (confirmed by the owner, Q75) and are corrected, deleted, cancelled and printed like a bank deposit. A card of
one of the company's bank accounts stays on «واریز به بانک» as «کارت به کارت».

**The legal action's description (item 13).** «شرح اقدام حقوقی» is required: its box is drawn in red like every required field, and when
«ثبت اقدام حقوقی» is pressed without it the reason is written under the box and the cursor is put in it.

**The cheque card in the receipts lists (items 14 and 20).** A click or a double click on a row of a cheque receipt — in the list under
the forms and in «فهرست جامع دریافت‌ها» — opens, at the bottom of the screen, the **cheque card** of each cheque of that receipt: every step
with its date, the status after it, its details and its user, and the vouchers of the steps. **A click on a card closes it** («بستن» is
there too). In the list under the forms a click on one cheque number opens that cheque's card only.

**Cheque number in the lists (item 20).** Both lists have the column «شماره چک», a box «شماره چک» that finds a receipt by (part of) the
number of one of its cheques, and the column in the printed list. The receipts list answers each cheque's id, number and kind with its
status (`ChequeStatusView`).

**Amount in words above a thousand milliard (item 15).** «میلیارد» is said once, after the whole number of milliards: 4,500,000,000,000
is «چهار هزار و پانصد میلیارد ریال» (it was «چهار هزار میلیارد و پانصد میلیارد»).

**Sheba and card numbers (items 16 and 17).** Every Sheba box (payer's Sheba of a Paya or Satna deposit, the transfer of a payment
request, «ذینفعان / متعهدین / ضامنین») is the same box with **«IR» fixed inside it**; the 24 digits are typed after it and counted under
the box. The refusal the owner met was not about the length: the 24 digits were refused for their **check digits** (the two digits after
IR are calculated from the rest, so a number with a mistyped or made-up digit is not a Sheba), with a text that spoke of "IR and 24
digits". A wrong length and wrong check digits are now two refusals with their own words (`Receipt.ShebaInvalid` /
`Receipt.ShebaCheckDigits`, the same for payment requests), and the box says which it is while the number is typed. The same for the
16-digit bank card number (`BankAccount.CardNumberInvalid` / `CardCheckDigit`, petty cash and payment requests alike): its last digit is
a check digit.

**«چک تضمین شده صیاد» (item 18).** The kind called «چک رمزدار بانکی» is now «چک تضمین شده صیاد» on every screen and printed form. Its
course is that of every cheque (the owner: no different course is needed). Because its bank registered it in Sayad, the company does
not register it but checks it there: for this kind the step «ثبت صیادی» is named **«کنترل چک در صیاد»** and its status «کنترل چک در صیاد
انجام شد» (Q71 asks whether these names are right).

**No cancellation after «ثبت صیادی» (item 19).** A cheque in the cash desk that is «ثبت صیادی شد» is not cancelled: the step
SayadRegistered → Cancel left the lifecycle table, «ابطال» is shown switched off on such a row with the reason, and the server refuses
with `Instrument.SayadRegisteredNotCancelled`. Such a cheque is deposited, transferred, or handed back to its payer; since a
replacement needs a cancellation first (Q62), it is not replaced either. A cheque that came back from the bank or bounced is cancelled
as before (Q72).

**Printed receipts (item 21).** «چاپ رسید» shows and prints the receipt of **cheques, cash and a deposit into a bank account**, as the
receipt of promissory notes already was: the company's name and logo, number and date, payer, purpose group and purpose, what was
received with the total in figures and words, a sentence confirming the receipt, and three signatures (handed over by, received by the
treasury, approved by). It is offered beside the message after saving, on each row of the list under the forms, and on the opened
receipt in «فهرست جامع دریافت‌ها». The sentences and signatures are proposed (Q73).

Code: `InstrumentLifecycle`, `Instrument.CancelReceived`, `DepositMethodRules.ShebaShape` / `ShebaCheckDigitsFit`, `ReceiptChequeStatus`,
`ChequeStatusView`; ui-kit `ShebaInput.vue`, `cardNumberHint`, `amountInWords`, `instrumentKindName`, `chequeStateName(…, kind)`; receipts
remote `ChequeCard.vue`, `cheque.ts`, `ReceiptSheet.vue`, `ReceiptPrint.vue`, `CardDeposit.vue`, `Receipts.vue`.
