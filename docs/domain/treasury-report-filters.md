# Treasury selective reports: the conditions of the filter screen

> Farsi version: [treasury-report-filters.fa.md](treasury-report-filters.fa.md). Keep both in step when either changes.

**Owner's request (5 Dec 2026):** using the accounting system's screen «گزارشات انتخابی» (two screenshots: saved reports; the panels
«حساب‌ها», «اسناد», «سال مالی و خروجی»), list the conditions needed to produce every kind of treasury report from the data the
treasury records about receipts, payments and payment requests. Look also at the reports of the old program (first generation) and at
the lists and forms of receipts, payments and requests already built.

**Status: design, nothing built.** Reports belong to Phase G (`reporting-svc`), but the screen can start earlier with the subjects
whose data already exists (receipts, received cheques and notes, payment requests). Questions for the owner: section 8 (QR1–QR13);
**the owner answered all of them on 5 Dec 2026** (QR8 after it was asked again in plain words; QR13 followed from QR8); this document follows the answers.
A picture of the screen (mock-up, no real data): [treasury-report-screen.html](mockups/treasury-report-screen.html).

Sources: the old program's manual, section 10 «گزارشات» and sections 2-8, 3-8, 3-7 (`legacy/manuals/old-version-manual.txt`), its
report forms and queries (`legacy/access`), the MVC version's reports (`legacy/mvc`, `*.mrt`), and the fields of the current
system (`Receipt`, `Instrument`, `InstrumentLifecycle.cs`, `PaymentRequest`, Basic Information).

## 1. The screen, like the accounting screen

The treasury report screen copies the layout the users already know from the accounting system:

| Part of the accounting screen | Treasury screen |
|---|---|
| Three large cards at the top (مرور و اصلاح حسابها · گزارشات انتخابی · گزارش سنی حسابها) | **«گزارش‌های آماده خزانه»** · **«گزارشات انتخابی خزانه»** · **«گزارش سررسید و سنی اسناد»** |
| Buttons of the ready reports (تراز آزمایشی، دفتر روزنامه، …) | Buttons of the ready treasury reports (section 6): each opens the selective screen with its conditions already filled |
| «گزارش‌های ذخیره‌شده»: search by name, «گزارش‌های من» / «همه گزارش‌ها», «نام برای ذخیره شرط‌های فعلی», «ذخیره با این نام» | The same, with «گزارش‌های من» / **«گزارش‌های مشترک»**: any set of conditions can be saved under a name, for oneself or ticked «مشترک با همهٔ کاربران»; others see only the shared ones (QR5) |
| Panels «حساب‌ها», «اسناد», «سال مالی و خروجی» | **Panel 0 «موضوع گزارش»** then panels A «تاریخ و شماره»، B «طرف حساب، بابت و واحد»، C «بانک، صندوق و نوع وجه»، D «چک و سفته»، E «درخواست وجه»، F «سال مالی و خروجی» and the advanced G «شرط‌های دلخواه» |
| «فقط این حساب‌ها» / «به‌جز این حساب‌ها», ranges «از … تا», wildcard «۰۵؟؟», lists «۵، ۸-۱۲» | Used the same way for تفصیل codes, receipt/request numbers, cheque numbers and purpose groups |
| Ticks of document kinds (سند افتتاحیه، سند اختتامیه، …): untick to leave out | Ticks of receipt kinds, deposit methods, payment methods, cheque statuses, request states |

Every panel shows only the conditions that make sense for the chosen subject; an empty condition means "all". On a phone (360 px)
and a tablet (768 px) the panels stack one under the other, right to left (ADR 0006). The conditions used are printed at the top of
the report, with the company's name and logo, the date and time of printing and the user.

## 2. Panel 0 «موضوع گزارش» (what one row of the report is)

The accounting screen always reports on voucher lines. Treasury has several kinds of records, so the user first chooses the subject:

| # | Subject | One row = | Data available |
|---|---|---|---|
| S1 | دریافت‌ها (receipts) | one receipt (cash, bank deposit, cheques, notes) | now |
| S2 | چک و سفته‌های دریافتی (received cheques and notes) | one cheque or note | now |
| S3 | گردش (مراحل) چک و سفته‌های دریافتی (steps) | one step of a cheque or note (deposit, collected, bounced, endorsed …) | now |
| S4 | پرداخت‌ها (payments) | one payment | Phase E |
| S5 | چک و سفته‌های پرداختی (issued cheques and notes) | one issued cheque or note | Phase E (the domain exists, no screen yet) |
| S6 | درخواست‌های وجه (payment requests) | one request (with its payments) | now |
| S7 | گردش و موجودی بانک و صندوق (bank and cash-desk movements and balances) | one movement, with the opening balance and the running balance | partly now (receipts and opening balances); complete with Phase E |
| S8 | تنخواه گردان (petty cash) | one payment or top-up of a petty cash | later (petty-cash operations are not built) |
| S9 | اسناد حسابداری خزانه (treasury vouchers) | one voucher line | now (confirmed vouchers); sending: Phase F |

## 3. Panels A–E: the conditions

Every condition lists the subjects it applies to; section 2 says which subjects have data today.

### Panel A «تاریخ و شماره» (like «اسناد» of the accounting screen)

| Condition | Meaning | Subjects |
|---|---|---|
| **نوع تاریخ** + از … تا | Which date the range applies to: تاریخ دریافت / پرداخت / درخواست · تاریخ سررسید · تاریخ مرحله (e.g. date of deposit, of collection or bounce, of endorsement or return) · تاریخ تحویل (issued) · تاریخ تایید سند · تاریخ تایید درخواست · تاریخ ابطال; or **«بدون محدودهٔ تاریخی»**. Default, as in the old forms: 1 Farvardin of the year to today | all |
| **وضعیت در تاریخ** («تا تاریخ») | The status of each cheque and the balance of each account **as it was on that date**, read from the history — e.g. which cheques were in the cash desk on 1405/06/31, to match the ledger at month end | S2, S5, S7 |
| شماره (رسید / برگه / درخواست) از … تا | Ranges as in the accounting screen | S1, S4, S6 |
| فقط این شماره‌ها / به‌جز این شماره‌ها | Lists such as «۵، ۸-۱۲» | S1, S4, S6 |
| شماره پیگیری / فیش / مرجع شامل | Tracking, slip or bank reference contains | S1, S3, S4 |
| شرح (بابت یا توضیحات) شامل | Text in purpose or description; **«شامل یکی از این کلمات»** (several words, any of them — the old «Findtext» list) | all |
| وضعیت ثبت | ثبت شده · ابطال شده · همه (**default: cancelled left out**, as in the current lists) | S1, S4 (requests: the states of panel E) |
| سند حسابداری | تایید شده · تایید نشده · همه | S1, S3, S4, S9 |
| ثبت کننده / تاییدکننده | User who recorded or confirmed | all |
| شمارهٔ چک / سفته | One number, for a quick look-up from any subject | all |

### Panel B «طرف حساب، بابت و واحد» (like «حساب‌ها»)

| Condition | Meaning | Subjects |
|---|---|---|
| نوع حساب تفصیل | Type of the تفصیل (مشتریان، اشخاص و شرکتها، کارکنان …) | all |
| **طرف حساب**: فقط این تفصیل‌ها / به‌جز این تفصیل‌ها, wildcard («۲۰۱۰؟؟») | Payer of a receipt, beneficiary of a request or payment, receiver of an endorsed cheque, drawer of a cheque or obligor of a note | all |
| نقش طرف حساب | پرداخت کننده · ذینفع · گیرندهٔ خرج چک · صادرکننده/متعهد · ضامن سفته | S2, S3, S5 |
| فقط طرف حساب‌های حساس | Only payers and beneficiaries whose تفصیل carries the tick «طرف حساب حساس» (Basic Information, set by the treasurer; QR8 (d), QR13) | all |
| گروه بابت: فقط این‌ها / به‌جز این‌ها | Receipt or payment purpose groups (each group has its ledger account) | all |
| بابت | From the list of the group, or text contains | all |
| عطف ۱ / عطف ۲ | Value of the group's references (e.g. invoice number) | S1, S4, S6 |
| واحد سازمانی | Receiving unit (receipts) or requesting unit (requests) | S1, S4, S6 |
| درخواست کننده · مرکز هزینه | From the requester | S6, S4 |
| وجوه حاصل فروش | بله · خیر · همه | S1 |

### Panel C «بانک، صندوق و نوع وجه»

| Condition | Meaning | Subjects |
|---|---|---|
| حساب بانکی شرکت: فقط این‌ها / به‌جز این‌ها (several ticked) | Account received into, paid from, or a cheque deposited to | S1, S2, S3, S4, S7 |
| نوع حساب بانکی | جاری قرض‌الحسنه · پس‌انداز · کوتاه‌مدت · بلندمدت · تسهیلات · پشتیبان | S7 |
| بانک (of the company's account) · شعبه | All accounts of one or several banks | S1, S4, S7 |
| صندوق · تنخواه گردان | Cash desk or petty cash | S1, S4, S7, S8 |
| **نوع دریافت** (ticks) | نقدی · واریز به حساب / کارتخوان · چک · سفته | S1 |
| **نوع واریز** (ticks) | پایا · ساتنا · انتقال داخلی · واریز نقدی در شعبه · کارت به کارت · درگاه پرداخت · کارتخوان (POS) | S1 |
| **نوع پرداخت** (ticks) | چک روز · چک مدت‌دار · چک تضمینی · نقدی · سفته · سفته تضمینی · نقل و انتقال بین بانکی · کارت به کارت | S4, S6 |
| ارز | ریال · each foreign currency · همه | all |
| مبلغ از … تا | On the amount or on its Rial equivalent | all |

### Panel D «چک و سفته» (only for S2, S3, S5)

| Condition | Meaning |
|---|---|
| جهت | دریافتی · پرداختی |
| **نوع سند** (ticks) | چک · چک بانکی · چک تضمینی · سفته · سفته تضمینی · اقساط · سایر; and «روز» / «مدت‌دار» |
| **آخرین وضعیت** (ticks) | Received: نزد صندوق · ثبت صیادی شد · در جریان وصول · وصول چک · عودت چک از بانک · برگشت چک (سفته: واخواست شده) · اقدام حقوقی · تعویض چک · خرج شده · عودت از صندوق (سفته: مسترد شده به متعهد) · ابطال شده. Issued (Phase E): در جریان صدور · صادره · تحویل شده · وصول شده · برگشت شده |
| **مرحلهٔ انجام‌شده در دوره** | Cheques that had a given step in the date range of panel A (e.g. all deposited in Mehr, all bounced this year) |
| **حالت‌های ویژه** (old «HepcoRep» status list) | «سررسید گذشته و وصول‌نشده» (in the cash desk, at the bank or bounced) · «سررسید گذشته و نزد صندوق» · «سررسید گذشته و در جریان وصول» · «وصول شده تا سررسید / پس از سررسید» · «برگشتی و عودت‌نشده» |
| **سررسید** از … تا | And quick choices: «سررسید گذشته» · «سررسید تا «چند روز جلوتر»» (the number of panel F) · «بدون سررسید (تضمینی / عندالمطالبه)» · «سررسید چک» mark (due but still in the cash desk or at the bank) |
| شماره چک / سفته از … تا · شناسهٔ صیاد | |
| ثبت صیادی | انجام شده · انجام نشده |
| بانک صادرکننده · شعبه · شهر · خارج از مرکز | Drawee bank of a received cheque |
| حساب واگذاری | Company account a cheque was deposited to |
| دسته چک · سری (پرداختی) | Issued cheques of one cheque book |
| گواهی عدم پرداخت دارد · در اقدام حقوقی · تعویضی | Bounced items with certificate, in legal action, replaced or replacement cheques |
| سفته: دلیل دریافت · کاغذی / الکترونیکی · معین / عندالمطالبه · اصل سند دریافت شد / نشد · ضامن | Note terms |
| خرج شده بابت درخواست وجه شماره … | Endorsed cheques that paid a request |
| پرداختی (Phase E): تحویل شده / نشده · ابطال شده · تبدیل مدت‌دار به نقد · اقساط وام (شمارهٔ وام) | Old «چکها و اسناد پرداختنی صادره» and «اقساط پرداختنی» |

### Panel E «درخواست وجه» (only for S6, and S4 for "paid against request")

| Condition | Meaning |
|---|---|
| **وضعیت** (ticks) | ثبت شده · تایید شده · پرداخت شده · ابطال شده; plus **«پرداخت ناقص»** (approved, partly paid) |
| اولویت | عادی · فوری · خیلی فوری |
| سررسید درخواست از … تا | |
| پرداخت از | حساب بانکی · صندوق · «خزانه تعیین می‌کند» (not chosen) |
| تاریخ تایید از … تا · تاییدکننده | |
| **مدت انتظار** | Days since registration (waiting for approval) or since approval (waiting for payment): more than … days |
| مانده پرداخت‌نشده از … تا | |
| پرداخت جمعی دارد · تصویر ضمائم دارد | بله · خیر · همه |

## 4. Panel F «سال مالی و خروجی»

| Condition | Choices |
|---|---|
| سال‌های مالی | Ticks of the **last five fiscal years** (owner, QR10); several years either **one after another** (separate output per year, as in accounting) or **together** (one list across years — useful for cheques received in one year and due in the next) |
| شرکت | Later (ADR 0005): in a group, one or several companies, one column per company and a total |
| **شکل خروجی** | **فهرست ریز** (one row per record) · **خلاصه با گروه‌بندی** (up to two levels) · **سررسیدی / سنی** (aging buckets) · **ماتریسی** (rows × columns, e.g. bank × month of due date) · **کارت** (the full history of each cheque or request) |
| گروه‌بندی بر اساس | طرف حساب · حساب بانکی · بانک · صندوق · گروه بابت · بابت · واحد سازمانی · درخواست کننده · نوع دریافت / پرداخت · نوع واریز · آخرین وضعیت · نوع سند · روز / هفته / ماه تاریخ · ماه سررسید · کاربر |
| ستون‌های سنی | Default: overdue more than 90, 61–90, 31–60, 1–30 days; due in 0–30, 31–60, 61–90, more than 90 days. Also the old program's **امروز · تا پایان هفته · تا پایان ماه · بعد از ماه جاری**, and the **12 months of a year** (فروردین … اسفند) from a chosen month. The buckets can be changed |
| **«چند روز جلوتر»** | Two numbers the user types, one for receivables and one for payables, used by every report and alarm of items due soon (owner, QR8 and QR12); each user's last choice is remembered. Likewise **«مبلغ بیش از …»** of «حساس» items (QR13) |
| تاریخ آینده / «… روز آینده» | For forecasts: payables and receivables due between the report date and a future date (old «خلاصه وضعیت نقدینگی») |
| ستون «مهلت» | Days left to the due date (negative = overdue), on every list of cheques |
| ستون‌ها و ترتیب | Which columns, and the sort order |
| مبالغ | Each currency separately · Rial equivalent · both; **ریال or تومان** (owner, QR9: both are offered) and **هزار · میلیون** (the old reports' ÷1000 and millions) |
| شرط جمع گروه | Like «ماندهٔ حساب‌ها» of the accounting screen: بدون شرط · جمع بیش از … · فقط گروه‌های با مانده |
| خروجی | Screen · print (A4 portrait or landscape) · **Excel and PDF for every user** (owner, QR7) |

### Panel G «شرط‌های دلخواه» (advanced, closed by default)

The old program's «جستجوی مرکب» (manual 3-6): the user adds rows **field + operator + value**, joined by **و / یا**, and chooses a
sort on several fields. Fields: any field of the chosen subject. Operators: مساوی · مخالف · بزرگ‌تر · کوچک‌تر · بین · شامل · شروع با ·
خالی است. It covers rare questions without a new report; the panels above remain the normal way.

## 5. Rules of the report screen

1. A report only reads; it changes nothing.
2. Cancelled receipts and requests are left out unless asked for (as in the current lists' totals «جمع (بدون ابطال‌شده‌ها)»).
3. Totals are per currency; the Rial equivalent uses the rate recorded on each item.
4. Dates are typed in Jalali; «وضعیت در تاریخ» is computed from the steps' dates, not from today's state.
5. Every report prints the conditions it was run with, so a printed report can be produced again.
6. Users see only the reports and the bank accounts their rights allow (rights come with the Keycloak login; answer to QR6). In the
   MVC version a user without full rights saw only their own requests.
7. Things of the old programs not repeated: «Hepco» sub-types (another company's customisation — becomes a saved report if needed);
   amount filters that meant "equal" in one place and "more than" in another (now always a range); report buttons that led nowhere.

## 6. Ready reports (buttons at the top) and where they come from

Each ready report is a saved set of conditions. Source: the old program's manual, section 10, unless noted.

| Ready report | Subject and conditions | Old program |
|---|---|---|
| خلاصه گردش عملیات روزانه | S1+S3+S4+S7, date = one day, grouped by kind | 10-1 |
| گزارش نقدینگی (روزانه) | S7 balances at the end of a day, by bank account and cash desk, plus cheques in the cash desk and at the bank | 10-2 |
| خلاصه وضعیت نقدینگی | S7 + S2 + S5 grouped by account; cheques due in the coming period | 10-3 |
| گردش حساب (پرینت بانک) | S7, one bank account, date range, running balance | 10-4 |
| گزارش جامع دریافت‌ها و پرداخت‌ها / گزارش بابت‌ها (منابع و مصارف) | S1+S4, date range, grouped by purpose group and purpose | 10-5 |
| گزارش سررسید چک‌ها | S2+S5, due date range, grouped by day/month or bank | 10-6 |
| دریافتنی‌ها / پرداختنی‌های حساس | S2+S5 still open that meet **any** of the owner's five tests (QR8), each one a tick that can be switched off: (1) due within «چند روز جلوتر», one number of days for receivables and another for payables, as in the old program; (2) amount above «مبلغ بیش از …»; (3) overdue and not yet collected or paid; (4) bounced or in legal action; (5) payer or beneficiary marked «حساس» (QR13). Each row shows which test brought it in | 10-7 (Access `Sarresid_alarm`), widened by the owner |
| چک‌ها و اسناد دریافتنی | S2, latest status, grouped by status and payer | 10-8, 2-8 |
| چک‌ها و اسناد پرداختنی صادره | S5 | 10-9, 3-7 |
| واریز / برداشت – دریافت / پرداخت نقدی | S1 (cash and bank deposit) + S4 (cash and transfers) | 10-10, 3-8 |
| اسناد دریافتنی / پرداختنی و انتظامی‌ها | S2+S5, guarantee items (چک و سفته تضمینی) | 10-11 |
| گزارش دسته چک‌ها | Cheque books: used, voided, unused sheets per book | 10-12 |
| چک‌های برگشتی و اقدام حقوقی | S2, status برگشت چک / اقدام حقوقی, with certificate numbers | current screens |
| فهرست دریافت‌ها (current list) | S1, the conditions of «فهرست دریافت‌ها» | current screens |
| درخواست‌های در انتظار تایید / تایید شده جهت پرداخت | S6, state, sorted by payment method and priority | current screens; new-version manual |
| درخواست‌های پرداخت‌نشده بر اساس سن | S6, approved or partly paid, aging since approval | new |
| مغایرت با دفتر (اسناد تایید نشده) | S9 / S1, vouchers not confirmed | new |
| کنترل چک‌ها در تاریخ (حسابرسی) | S2 with «وضعیت در تاریخ»: what was in the cash desk / at the bank on a date | Access `D_Check_audit` |
| گزارش صندوق‌ها | S7 cash desks: opening balance of the day, received, paid, closing balance | MVC «گزارش صندوق ها» |
| موجودی بانک‌ها · سپرده‌های بانکی | S7 bank accounts at a date, current accounts or deposits | MVC «موجودی بانک», «گزارش سپرده های بانکی» |
| گردش حساب بانک به تفکیک گروه بابت | S7, one account, grouped by purpose group | MVC `SearchViewburse` |
| دریافتنی / پرداختنی آتی (ماهانه) | S2+S5 open items, matrix year × 12 months, optionally per payer/beneficiary | Access «تعهدات» (`Taaod`), MVC «دریافتنی /پرداختنی آتی» |
| وضعیت دریافت‌ها و پرداخت‌های ذینفعان | S2+S5 for one or several تفصیل, grouped by status | new-version manual (designed, not built) |
| اقساط وام | S5 instalments of one loan, paid / not paid | Access `Vams` |
| پرداخت‌های تنخواه گردان | S8, one petty cash, date range, approved / disputed, remaining balance | MVC «لیست پرداخت های تنخواه گردان» |
| هشدار سررسید (داشبورد) | On the treasury dashboard (owner, 5 Dec 2026): S2+S5 due within «چند روز جلوتر» (QR12), **plus three counts with their totals: items above «مبلغ بیش از …», overdue items not collected or paid, bounced items and those in legal action** (tests (a), (b), (c) of QR8); each opens the report «دریافتنی / پرداختنی‌های حساس» with that test | Access start-up alarms, MVC dashboard; widened by the owner |

### 6.1 Filters of the old programs and where they are now

Every filter found in the old Access program and in the MVC version has a place in the panels:

| Old filter | Panel |
|---|---|
| Choice of the date field (received, due, assigned/spent, collected/bounced, issued, delivered, cancelled, converted to cash), "no date range", ascending/descending | A, F |
| Status option groups of received and issued cheques; "overdue and …" specials; legal (`GoInlaw`) | D |
| Type: cheque (current, post-dated, guarantee, bank cheque), note, instalment, other, cash, deposit, withdrawal | C (kind of receipt / payment), D (kind of instrument) |
| Person contains / تفصیل code with type of تفصیل | B |
| بابت contains, بابت group, multi-word «Findtext» | A, B |
| Bank account (source or assigned), several banks, account type, branch, cheque book | C, D |
| مرکز / خارج از مرکز (Tehran / شهرستان) | D |
| Cheque, receipt, request and reference (عطف) numbers | A, B |
| Amount (exact or more than) | C (range) |
| Currency, Rial / foreign layout | C, F |
| Cash desk, petty cash | C |
| User who recorded | A; rights (QR6) |
| As-of date, future date, N days ahead, 12-month matrix, today/week/month buckets | A, F |
| Group by date / person / status / per cheque / بابت group; summary or detail; ÷1000, millions | F |
| Composite search with AND/OR and multi-level sort | G |

## 7. What can be built first

**First, for the pilot (owner, QR2):** receipts (S1), received cheques and notes with their steps (S2, S3), payment requests (S6) and
treasury vouchers (S9), with the ready reports that use only them (receipts list and receipts by purpose, received cheques by status and
due date, control of cheques at a date, bounced and legal action, requests waiting for approval or payment, vouchers not confirmed). Payments (S4, S5) and a complete S7 follow
Phase E; petty cash (S8) follows its operations; combined reports of a group follow the multi-company login.

**Built so far (slice 1, 5 Dec 2026, for the owner to try):** S2 with every condition of panels A–D and F that has data today, and the
ready reports «چک‌ها و اسناد دریافتنی», «گزارش سررسید چک‌ها», «سررسید تا چند روز جلوتر», «سررسید گذشته و وصول‌نشده», «چک‌های برگشتی و
اقدام حقوقی», «سنی چک‌های دریافتنی», «کنترل چک‌ها در تاریخ (حسابرسی)» and «اسناد تضمینی». Not yet: the role of the party (only the payer
is searched), the type of تفصیل, purpose groups (a received cheque keeps only its purpose text; its receipt has the group), «اصل سند»
and the note terms, certificate of non-payment, saved reports, the matrix and card layouts, composite search (panel G). Rule checks:
`ReceivedInstrumentReport` in cashflow-svc's domain.

## 8. Questions for the owner

| # | Question | Owner's answer (5 Dec 2026) |
|---|---|---|
| QR1 | Is the list of subjects (S1–S9) complete? | **Yes, on the whole.** |
| QR2 | Which ready reports are needed first, for the pilot? | **Receipts, received cheques and notes, payment requests and treasury vouchers.** |
| QR3 | Is a cheque's status on a past date needed (to match the ledger at month end)? | **Yes.** |
| QR4 | Aging buckets of 30/60/90 days? | **Yes**, changeable per report. |
| QR5 | Saved reports of other users: which are seen? | **Only those their maker shared.** |
| QR6 | Does a user see only the bank accounts, cash desks and units their rights allow? | **Yes.** |
| QR7 | Excel output: for every user or only some? | **For every user, and PDF too.** |
| QR8 | *Asked again in plain words:* in the old program «دریافتنی / پرداختنی‌های حساس» listed the items coming due within a few days (separate numbers of days for receivables and payables). Is «حساس» only that, or also (a) items above an amount, (b) overdue items not collected or paid, (c) bounced items and those in legal action, (d) items of payers or beneficiaries you mark? | **Exactly that, plus (a), (b), (c) and (d).** (a), (b) and (c) are **also shown on the treasury dashboard**. |
| QR9 | Amounts in Rial or Toman? | **Both:** the user chooses Rial or Toman. |
| QR10 | Multi-year reports? | **The last five fiscal years** can be chosen; separate per year or together, as the user chooses (default separate). |
| QR11 | Keep the old program's «جستجوی مرکب» (panel G)? | **Yes.** |
| QR12 | Alarm of items due soon: how many days ahead? | **A parameter «چند روز جلوتر» chosen by the user.** |
| QR13 | *New, from the answer to QR8:* (1) Is the amount of test (a) typed by each user, like «چند روز جلوتر», or set once for the company? (2) Who may mark a payer or beneficiary «حساس», and where — a tick on the تفصیل in Basic Information? | **Agreed as proposed:** (1) each user types the amount and it is remembered, like the days; (2) a tick «طرف حساب حساس» on the تفصیل in Basic Information, set by the treasurer, recorded with the date and the user. Not built. |
