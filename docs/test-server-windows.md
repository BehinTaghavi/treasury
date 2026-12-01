# Your own Windows PC as the Treasury test server

For the product owner. No programming needed: you install one free program, download the system, and double-click.
The system then runs on your PC and you use it in your browser at **http://localhost:8080**.
Only your PC can open it. The system has no login yet, so it is deliberately not reachable from other computers.

> **Test data only.** Do not type real Iran Nazho Co. data into the test system.

## 1. Check your PC (2 minutes)
- Windows 10 or 11, 64-bit.
- At least 8 GB of memory (16 GB is more comfortable). Check: *Settings → System → About → Installed RAM*.
- At least 20 GB of free disk space.

## 2. Install Docker Desktop (once, about 15 minutes)
Docker Desktop is the free program that runs the system's parts (database, login server, program, screens) on your PC.

1. Open https://docs.docker.com/desktop/setup/install/windows-install/ and click **Docker Desktop for Windows – x86_64**.
2. Run the downloaded installer. If it asks how to install, choose **All-users installation** and click **Yes** when Windows asks for permission
   (it needs to switch on the Windows feature *Virtual Machine Platform*; a per-user installation cannot).
   Keep the other ticks it suggests (including **Use WSL 2**) and click **OK**.
3. Restart the PC when it asks.
4. Open **Docker Desktop** from the Start menu. Accept the agreement. You can **skip** signing in and the survey.
5. Wait until the bottom-left corner of Docker Desktop says **Engine running** (green).

If the installer says the *Virtual Machine Platform* feature is not enabled: open the Start menu, type **PowerShell**, right-click
**Windows PowerShell → Run as administrator**, type `wsl --install`, press Enter, restart the PC and run the installer again.
If Docker Desktop shows another message about *WSL* or *virtualization*, take a screenshot and send it to Claude. These are one-time Windows settings, and Claude will tell you exactly what to click.

*Licence:* Docker Desktop is free for companies with fewer than 250 employees **and** less than USD 10 million yearly revenue.
If the company is bigger, use **Rancher Desktop** instead (free, open source, https://rancherdesktop.io).
In its first-start screen, choose the container engine **dockerd (moby)** and untick **Kubernetes**. Everything below works the same.

## 3. Download the Treasury system
1. While signed in to GitHub in your browser, open this link. It downloads the newest approved version as a ZIP file:
   https://github.com/BehinTaghavi/treasury/archive/refs/heads/main.zip
   (Until the first pull request is merged, Claude gives you a link to the version under review instead.)
2. In your Downloads folder, **right-click the ZIP → Properties**. If there is an **Unblock** tick box at the bottom, tick it and click **OK**.
   This stops Windows from blocking the start files.
3. **Right-click the ZIP → Extract All…** (with WinRAR: **Extract files…**) and extract it into **`C:\Treasury`**.
   Avoid *Documents* and *Desktop*: on many PCs they are synced with OneDrive, which can get in Docker's way.

## 4. Start it
1. In the extracted folder, open **deploy → windows**.
2. Double-click **Start Treasury**. A black window opens and shows progress.
   - **The first time takes 10–20 minutes.** It downloads about 2 GB and builds the system. Later starts take under a minute.
   - On a slow internet connection a download can break off. The window then says *Trying again* and continues where it stopped;
     you do not need to do anything. If it still fails after 3 tries, just double-click **Start Treasury** again later. What was already downloaded is kept.
   - If Windows asks *"Do you want to allow…"* for Docker, click **Allow**.
3. When the window says **Treasury is running at http://localhost:8080**, your browser opens the Receipts screen.
   You can close the black window; the system keeps running.
   - The window also shows **Version in this folder** (for example `5df88c1 2026-11-16`) and the folder it builds from.
     The same version appears at the top of every screen, next to the **English** button: compare it with the version
     Claude gives you to be sure the newest one is running. If the screen still shows an older one, press **Ctrl+F5**.

To open it again later, type **http://localhost:8080** in the browser, or bookmark it.

## 5. What you can try today
The **Receipts** area (دریافت‌ها), Basic Information, payment requests and — since 20 Nov 2026 — the first screens of **Payments** (پرداخت‌ها, steps 10 and 12; its own micro-frontend since 29 Nov 2026) work so far. Suggested checks:
1. Receive an ordinary cheque (number, bank, amount, received date like `1405/08/19`, due date, drawer, purpose). Press **ثبت** or Ctrl+Enter.
2. Open the tab **عملیات چک‌های دریافتی**. On the cheque's row record **ثبت صیادی** (its status becomes «ثبت صیادی شد»); only then can the cheque be ticked for **واگذاری به بانک** (deposit for collection). Then mark it **cleared** (وصول), on or after its due date. Watch the status change.
3. Receive another cheque and mark it **bounced** after depositing it. Try **return** (عودت) on another (for **ثبت انتقال / خرج چک** see step 8).
4. Enter a cheque with the **same bank and number** twice: you should get a duplicate warning, and it is still saved (open question Q1).
5. Type an impossible date like `1405/13/40`: you should get a clear error and nothing is saved.
6. In the white menu of **دریافت‌ها** (the column beside the dark-blue main menu; since 20 Nov 2026 it replaces the row of tabs) choose **دریافت سفته** (promissory notes): choose the obligor, the purpose group and the purpose, enter two notes with their amounts and due dates, and watch the total in figures and in words. Choose **عندالمطالبه**: the due-date column switches off. Choose **دریافت شد**: the date of the original is asked. Tick the checks of each note (or press **همه کنترل شد**); without them the receipt is refused. If somebody holds a role in «دریافت سفته» (Basic Information → **دارندگان مجوزها (فرم‌ها)**, since 22 Nov 2026; see step 11), the form lists those persons under **تأییدکنندگان**: tick who signs the receipt (nobody is compulsory). Press **ثبت و چاپ رسید**: the receipt opens for printing on one A4 sheet with the three signatures. The saved receipt is in **فهرست دریافت‌ها** with a **چاپ رسید** button.
7. Choose **عملیات سفته‌های دریافتی** in the same menu: tick one or more ordinary notes and deposit them at a company bank account (**واگذاری به بانک**); on the tab **نزد بانک** record **وصول** (a dated note is refused before its due date; a note **عندالمطالبه** is not), **عودت به شرکت** or **واخواست**; in the cash desk a note can be handed back (**استرداد به متعهد**), endorsed (**خرج سفته**, it pays an approved payment request) or cancelled. A guarantee note offers only **استرداد** and **ابطال**. Click a row to see the note's card with every step and its voucher.
8. **ثبت انتقال (خرج چک)** (since 19 Nov 2026): (a) in **اطلاعات پایه** → **ذینفعان / متعهدین / ضامنین** press **جدید**, tick **ذینفع**, choose the person's تفصیل (the list shows staff, customers, persons and companies, and suppliers only), type a real national code and press **ذخیره**; the entry appears in the list under the form. For a test Sheba use `IR46 0120 0000 0000 3123 4567 89` (a made-up number is refused, and the message now says its check digits are wrong). (b) In **دریافت‌ها** → **عملیات چک‌های دریافتی** record **ثبت صیادی** on a cheque in the cash desk. (c) In **درخواست وجه** fill in the request; in the part **نحوه پرداخت** at the bottom (the treasurer's part, step 16) choose **ثبت انتقال (خرج چک)**, choose that cheque (its number, due date and who gave it appear; the amount is the cheque's), press **ثبت نحوه پرداخت**, then press **تایید** in the list **در حال تایید**. (d) Back in **عملیات چک‌های دریافتی** press **ثبت انتقال (خرج چک)** on the cheque's row, type the Sayad tracking code and press **ثبت**: the status becomes «ثبت انتقال شد (خرج چک شد)». (e) On the cheque card press **چاپ برگ پرداخت (رسید واگذاری چک)**: the sheet has its own number (1, 2, … in each fiscal year). To have more signers on it, give somebody a role in «ثبت انتقال (خرج چک)» first (Basic Information → **دارندگان مجوزها (فرم‌ها)**, step 11); the transfer step then lists them to tick. (f) **دریافت سفته**: the obligor and the guarantors are now chosen only from the persons ticked **متعهد** / **ضامن** in **ذینفعان / متعهدین / ضامنین**; define them there first. A cheque that is not yet «ثبت صیادی شد» has no «ثبت انتقال» button, and a cheque without its approved request shows a yellow note instead.
9. **واریز به کارت بانک** (since 20 Nov 2026): (a) in **اطلاعات پایه** → **تنخواه گردان‌ها** make sure a petty-cash holder keeps the money on a **کارت بانک** (tick it and type the card number), or in **اطلاعات پایه** → **کارت‌های بانک شرکت (بدون حساب بانکی)** press **کارت جدید** and enter a company card with its bank, معین and تفصیل (a made-up card number is refused: its last digit is a check digit); (b) in **دریافت‌ها** → **واریز به کارت بانک** choose the payer, the purpose group, the card and the kind of deposit (کارت به کارت، واریز نقدی در شعبه or درگاه پرداخت), type the amount and watch the voucher under the form: the petty-cash account (or the card's own account) is debited; (c) save, press **چاپ رسید**, and find the receipt in the list under the form.
10. **نقل و انتقال بین بانکی** (since 20 Nov 2026, your report no. 7; with your answers of 21 Nov 2026) — you need two company bank accounts in **two different banks**, one of them a current account with a cheque book (**اطلاعات پایه** → **حساب‌های بانکی شرکت**, **دسته چک‌ها**), and in **اطلاعات پایه** → **شابلون اسناد خزانه داری** the accounts **وجوه در راه**, **هزینه کارمزد خدمات بانکی** and **اسناد پرداختنی**. (a) **اطلاعات پایه** → **سقف‌های انتقال الکترونیکی**: the limits of پل, پایا and ساتنا are the figures of your report; change one, press **ذخیره**, and it applies at once. (b) **درخواست وجه**: on a new form, in the part **نحوه پرداخت**, choose **نقل و انتقال بین بانک‌های شرکت** — the form then asks for the source account (انتقال دهنده) and the destination account (انتقال گیرنده) instead of a beneficiary — press **ثبت نحوه پرداخت** (only the treasurer registers such a request, both parts at once) and approve it in **در حال تایید** (**تایید پرداخت**). Without an approved request no transfer is saved. (c) **پرداخت‌ها** (main menu) → **انتقال الکترونیکی بین بانک‌های شرکت**: choose the approved request; the two accounts are filled from it. The form offers «انتقال داخلی» for two accounts of one bank and «پل / پایا / ساتنا» for two banks; choose حضوری or غیرحضوری, type the amount (not more than what remains on the request) and, if you wish, **کارمزد بانک**, and watch the voucher (the fee has its own two lines; if your account «هزینه کارمزد خدمات بانکی» is one with تفصیل, the form also asks for **تفصیل کارمزد**). Under the limits the form says how many orders this account already sent today by the chosen way, and under the amount how many payments the request already has. Try پایا غیرحضوری with 4 milliard Rial: it is refused, with the limit named; ساتنا with 1 milliard is refused too. Save a transfer, then **ویرایش**, **حذف** (the row stays, marked «حذف شده», and the request is to be paid again) and **تایید سند** in the list under the form. (d) **پرداخت‌ها** → **پرداخت چک – نقل و انتقال (انتقال دهنده)**: choose the approved request, the cheque book and the sheet, type the first four digits of the Sayad ID, the amount and the due date, and press **ثبت**. With the tick **چک در سامانهٔ صیاد ثبت شد** the status is «پرداخت ثبت صیاد شد»; without it the cheque waits for **ثبت صیادی پرداخت** and can until then be cancelled with **ابطال چک** (its sheet becomes void; a new transfer needs a new cheque). A cheque with a later due date shows «اسناد پرداختنی» on its voucher; on or after the due date press **ثبت سررسید** to move it to the bank. In the list press **ثبت در دریافت (انتقال گیرنده)** on the cheque's row. (e) **دریافت‌ها** → **دریافت چک – نقل و انتقال (انتقال گیرنده)** shows the same cheque as received; in **عملیات چک‌های دریافتی** it is «نزد صندوق» with the mark «نقل و انتقال»: record **ثبت صیادی** (refused until «ثبت صیادی پرداخت» is recorded), then **واگذاری به بانک** (only the destination account is offered), then on its due date **وصول** — the transfer becomes «وصول شد» on both screens. Each step shows its voucher.

11. **دارندگان امضای مجاز و دارندگان مجوزها** (since 22 Nov 2026, your report no. 8) — all in **اطلاعات پایه**: (a) **دارندگان امضای مجاز (اسناد بهادار)** → **صاحب امضای جدید**: type a name, choose **سمت** from the list (choose **سایر** and a box opens for the position), tick what the person may sign — **چک**, **سفته**, **قراردادها و سایر اسناد تعهدی**, any combination — type an extension and an e-mail address, press **انتخاب فایل اسکن امضا** and choose a PNG or JPEG picture of a signature, then **ذخیره**. Enter three persons ticked «چک». Untick all three ticks on a new one: it is refused. The part «قاعدهٔ امضای اسناد بهادار» is gone from this page. (b) **حساب‌های بانکی** → **ویرایش** on an account (or a new one): at the bottom, in **دارندگان امضای مجاز**, type **تعداد امضا** 2, press **تعریف دارنده امضاء مجاز اول**, choose a person and **امضای ثابت**; press **رکورد جدید** twice and choose two more persons with **امضای متغیر**; the scan of each signature shows in its row; **ذخیره**. The list shows «۲ امضا از ۳ نفر». Try **تعداد امضا** 4 with three persons, or two «ثابت» with **تعداد امضا** 1: both are refused with a message. Open another bank account: it has its own, separate signatories. Back on the signatories page the three persons are marked «در حساب بانکی» and have no **حذف** button. (c) **دارندگان مجوزها (فرم‌ها)** → **دارنده مجوز جدید**: name, **سمت سازمانی / شغل**, then under **نقش** tick **تایید کننده (اول)** — the list of treasury operations opens — and tick **دریافت سفته** and **درخواست وجه**; tick a second role, e.g. **تصویب کننده (اول)**, with other operations; tick **سایر**, type its title and choose its **جایگاه در گردش کار** (where it stands among the four steps; the list then shows the roles in that order). The grey tag beside a ticked role, «… عملیات انتخاب شده», only counts the operations ticked under it. Save without a role, or with a role and no operation: both are refused. (d) Open **دریافت‌ها** → **دریافت سفته**: the persons with a role in «دریافت سفته» are listed under **تأییدکنندگان** with their role and job. On a phone or a narrow window the three lists become cards. **Tell Claude:** whether the list of operations is right, and your answers to the questions Q86–Q93 and QP1–QP9.

12. **پرداخت‌ها → ثبت انتقال (خرج چک)** (since 29 Nov 2026; «پرداخت‌ها» is now a micro-frontend of its own): (a) as in step 8, write and approve a payment request of the kind **ثبت انتقال (خرج چک)** for a received cheque that is «ثبت صیادی شد»; (b) open **پرداخت‌ها** → **ثبت انتقال (خرج چک)**: the request is listed with its cheque and the cheque's latest status; press **ثبت انتقال**, type the date and the Sayad tracking code of the transfer, tick who signs the payment sheet and press **ثبت انتقال**; (c) the request moves to the list below, where **چاپ برگ پرداخت** prints the sheet. The two transfer screens of step 10 are on the same menu. **Microphone:** in Chrome or Edge, press **🎤** beside «بابت» or a «توضیحات» box, allow the microphone once, speak in Persian and press 🎤 again; the words are added to the box. **Dates:** the calendar icon beside every date box opens a Shamsi month; **امروز** fills today.

13. **Payments** (پرداخت‌ها, 29 Nov 2026; since 30 Nov 2026 in the same white menu as step 12): first enter and approve a few payment requests on **درخواست وجه** (methods چک روز، چک مدت‌دار، پرداخت نقدی، سفته، سفته تضمینی). Open **پرداخت‌ها**: the tab **درخواست‌های وجه آماده پرداخت** lists them by method and priority; click a row to see it, press **پرداخت** to open its form filled in from the request.
   - **پرداخت از طریق چک:** the first cheque takes the remaining amount from the account and cheque book of the request; lower it and press **+ ثبت چک بعدی** for a second cheque (another account is allowed). The cheque number is the book's next sheet unless you type one. Save: the cheques are listed under the form; tick **ثبت صیادی شد** and only then press **تحویل** (handed to the beneficiary).
   - **پرداخت نقدی از صندوق:** choose the cash desk and save; **ثبت و چاپ برگ پرداخت** prints the sheet.
   - **پرداخت سفته:** first register the blank notes you bought under **اطلاعات پایه → دفتر سفته‌های سفید** (first serial, how many, the ceiling printed on them); the form then offers the next note of the batch and refuses an amount above the ceiling (choose «بدون دفتر» for an older note and type its number). Type the receiver, the due dates and amounts of the notes, press **همه کنترل شد** for each note, and save; the sheet prints for the receiver's and the treasury's signatures.
   - **ابطال و تعویض:** in **فهرست برگ‌های پرداخت**, open a cheque sheet and press **ابطال** on a cheque, type the reason and press **ابطال شود**. The cheque shows «ابطال شده», its reversal voucher appears under the sheet, and the request is back in **درخواست‌های وجه آماده پرداخت** to be paid again with a new cheque.
   - **خروج از ثبت قطعی (تنخواه):** after **ثبت قطعی** of a petty cash statement, and before **تایید سند** and the top-up request, press **خروج از ثبت قطعی (رئیس حسابداری)**, type the reason and press **خارج شود**; the statement is a draft again, the reopening is listed under the buttons, and it is recorded again after the correction.
   - **نقل و انتقال و کارت به کارت:** pay a request of method «نقل و انتقال» or «کارت به کارت». The bank account of the request and the beneficiary's Sheba (or card) are filled in; choose پایا، ساتنا، پل or انتقال داخلی, type the bank's **کد پیگیری** and save. The balance bar under the form shows the account's balance before and after; a payment that would make it negative is refused (enter the account's opening balance under **موجودی اول دوره** first).
   - **ثبت پرداخت‌های تنخواه گردان:** choose the holder (Basic Information → **تنخواه گردان**), enter the payments row by row (date, an allowed purpose group, purpose, amount); untick **تاییدیه** for one that is not accepted; a payment above the ceiling turns red. Press **ذخیرهٔ پیش‌نویس**, come back later and choose the draft to continue; then **ثبت قطعی**, **تایید سند**, and **صدور درخواست وجه ترمیم** (define the holder under **ذینفعان** and a payment purpose group «ترمیم تنخواه گردان» with the petty cash's own account first). The request appears on **درخواست وجه** for approval.
   - The voucher of every form is shown under it; set the new accounts «اسناد پرداختنی», «چک انتظامی به عهده شرکت» and «سفته انتظامی به عهده شرکت» in **اطلاعات پایه → شابلون اسناد خزانه داری**. The tab **فهرست برگ‌های پرداخت** lists the saved sheets with **تایید سند** and **چاپ برگ پرداخت**; a request paid in full leaves the list of requests ready for payment.

14. **Company name and logo:** open **اطلاعات پایه** → **مشخصات شرکت**, type the company's name, choose the city of the legal address, choose the scanned logo file (PNG or JPEG, at most 1 MB) and press **ثبت**. The name and logo then appear at the top of every screen. On the same page you can fill in the address, the legal address with its postal code, and the company's official details (شناسه ملی, کد اقتصادی, شماره ثبت, تلفن, آدرس سایت, ایمیل); all are optional and will be printed at the top of forms later.

15. **Report no. 2 on the cloud treasury** (30 Nov 2026): (a) **درخواست وجه** → choose «چک روز (نقدی)» and open the calendar beside **سررسید**: only today and tomorrow can be picked; with «چک مدت دار» only the day after tomorrow or later. (b) **اطلاعات پایه → ذینفعان / متعهدین / ضامنین** → **جدید**, tick **ذینفع** and try to save without the bank, branch, account number or Sheba: each is asked for (a guarantor only may leave them empty). (c) **پرداخت‌ها → پرداخت نقدی از صندوق**, choose a request: the box **پرداخت جمعی دارد** at the bottom starts as the request says; tick or untick it, and pick the main beneficiaries from the list (your beneficiaries of Basic Information). (d) Choose the cash desk or bank account: the blue bar shows at its left the opening balance, «گردش بدهکار تاکنون», «گردش بستانکار تاکنون» and «مانده تاکنون». (e) Under each receipt form and each payment form there is the list of that kind, newest first, with the latest status of each; «همه» shows every kind.

16. **Payment requests in two parts** (your message of 29 Nov 2026 and answers QD1–QD5, QJ1): (a) **درخواست وجه** → **درخواست وجه جدید**: fill in everything except **نحوه پرداخت** and press **ثبت درخواست وجه**; the request appears in **تعیین نحوهٔ پرداخت (خزانه‌دار)** in the side menu. (b) There press **تعیین نحوه پرداخت**, choose how it is paid and press **ثبت نحوه پرداخت**: it moves to **در حال تایید**, where **تایید** sends it to **تایید شده جهت پرداخت**. (c) Choose a request in **تعیین نحوهٔ پرداخت** or **در حال تایید**, press **عودت به درخواست کننده** and type the reason: it moves to **عودت‌شده به درخواست کننده**; open it with **اصلاح و ثبت دوباره**, correct it and press **ثبت دوباره درخواست وجه**. (d) Beside **ذینفع** press **ذینفع جدید (F2)** (or the key F2) to define a beneficiary without leaving the request. (e) A small company: fill in both parts of a new form and press **ثبت نحوه پرداخت** once.

Anything that behaves differently from how your company works, or from the old program, is exactly what Claude needs to hear.
Write it down in plain words (Farsi is fine), with a screenshot if you can.

## 6. Every day
| You want to… | Double-click (in *deploy\windows*) |
|---|---|
| Start the system | **Start Treasury** |
| Stop it (frees memory; your test data is kept) | **Stop Treasury** |
| Delete all test data and begin again empty | **Reset test data** (asks you to type YES first; a copy is saved first) |
| **Send your test data to the reviewer** | **Export data** (the system must be running). A folder opens with the file *treasury-<date>.dump*. Send that file to the reviewer **privately** (e-mail, messenger or USB stick), **never through GitHub**. |
| Load test data from such a file (yours or the reviewer's) | **Import data**: choose the file and type YES. It replaces all test data; the data from before is saved first. |

**Your data is never reset** by a start or a newer version (1 Dec 2026). At every start a backup is made first, in
*%LOCALAPPDATA%\Treasury\data\backups* (the newest 10 are kept). To go back to one of them, use **Import data** and choose it there.
GitHub carries only the program, never data: the reviewer sees your data only after he imports the file you sent him.

The system also stops when you shut down the PC. After a restart it starts again by itself once Docker Desktop is running
(if Docker Desktop is set to start when you sign in to Windows), unless you had stopped it with **Stop Treasury**; then
double-click **Start Treasury** again.

## 7. Getting a newer version
After a pull request is merged, download the ZIP again (step 3), extract it to a **new** folder and double-click **Start Treasury** there.
Your test data is kept. It is stored inside Docker, not in the folder, and the passwords are kept in
*%LOCALAPPDATA%\Treasury\treasury.env*. Do not delete that file. You can delete the old folder.

## 8. If something goes wrong
- The black window shows a **red message**: take a screenshot of the whole window and send it to Claude.
- **"Docker Desktop is not installed"**: do step 2.
- **"Docker is not running"**: open Docker Desktop, wait for *Engine running*, and try again.
- **"Docker could not build the system after 3 attempts"**: usually the internet connection. Check it, then double-click **Start Treasury** again. Each try continues from what was already downloaded.
- **"Conflict. The container name ... is already in use"**: an earlier start was interrupted. Since 14 Nov 2026 **Start Treasury** clears this
  by itself; with an older download, use a newer one (step 7). Your test data is kept.
- The browser says **"This site can't be reached": the system is not started. Double-click **Start Treasury**.
- The PC becomes slow: use **Stop Treasury** when you are not testing.

## For the reviewer (technical)
`deploy/windows/treasury.ps1` (Windows PowerShell 5.1) wraps `docker compose -f deploy/docker-compose.yml`. Its `.env` lives in
`%LOCALAPPDATA%\Treasury\treasury.env` with generated passwords, `GATEWAY_ADDRESS=127.0.0.1` and `TREASURY_DATA_DIR`
(`%LOCALAPPDATA%\Treasury\data`, forward slashes; mounted into db-init as `/data`). It waits for the API (404 on an
unknown id) and the shell (200) before opening the browser. `reset` saves `backups\before-reset-<time>.dump` (pg_dump in the
postgres container, then `compose cp`) and runs `down -v`. `export` writes `export\treasury-<time>.dump` the same way. `import`
copies the chosen file to `import\` and runs `start`, which stops the four APIs first so they wait for db-init; `deploy/db-init.sh`
backs up, restores the file (drop/create database, roles from 000_roles.sql, `pg_restore --single-transaction`), renames it
`*.imported-<time>` (or `*.refused-<time>`, putting the backup back if the restore failed half-way) and applies the schema.
`start` runs `compose build` up to 3 times, then `up -d --remove-orphans`. Before that it removes containers named `<12 hex>_treasury-*`
(left by an interrupted recreate, which makes `up` fail with a name conflict); if `up` still fails it runs `down --remove-orphans`
(no `-v`, data volume kept) and tries `up` once more. Builds keep downloads in BuildKit cache mounts (`treasury-pnpm-store`,
`treasury-nuget`, `sharing=locked`), so a retry after a broken download continues where it stopped. The frontend install step comes before
`ARG APP`, so the shell and remote images share one install layer.
