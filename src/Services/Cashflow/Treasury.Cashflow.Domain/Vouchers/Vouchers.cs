using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Domain.Instruments;
using Treasury.Cashflow.Domain.Receipts;

namespace Treasury.Cashflow.Domain.Vouchers;

/// <summary>
/// The fixed accounts of the owner's voucher template («شابلون اسناد خزانه داری», resent 15 Nov 2026) that receipts and the steps
/// of received cheques use. Purpose groups, bank accounts and cash desks bring their own accounts; these are set once per company.
/// </summary>
public enum FixedAccount
{
    /// <summary>«اسناد نزد صندوق / اسناد دریافتنی»: received cheques in the cash desk, with the payer's تفصیل.</summary>
    ChequesInCashDesk,

    /// <summary>«چک های در جریان وصول»: one account for all banks, with the bank account's تفصیل (owner, 15 Nov 2026).</summary>
    ChequesInCollection,

    /// <summary>«اسناد واخواست شده»: cheques the bank returned unpaid, with the payer's تفصیل.</summary>
    ProtestedCheques,

    /// <summary>«چک انتظامی به نفع شرکت»: guarantee cheques received.</summary>
    GuaranteeChequesForCompany,

    /// <summary>«طرف حساب انتظامی»: the other side of guarantee cheques.</summary>
    GuaranteeCounterpart,

    /// <summary>«مطالبات سوخت شده»: debited when a received cheque is cancelled (owner's table «ابطال چک دریافتنی نزد صندوق»).</summary>
    BadDebts,

    /// <summary>
    /// «اسناد واخواست شده حقوقی شده»: cheques in legal action, with the payer's تفصیل (owner's answer to Q38, 18 Nov 2026: debited at the
    /// legal action, against «اسناد واخواست شده», or «اسناد نزد صندوق» for a cheque that was still in the cash desk).
    /// </summary>
    ProtestedChequesInLegal,

    /// <summary>
    /// «اسناد تضمینی حقوقی شده به نفع شرکت»: guarantee cheques and notes in legal action (owner's answer to Q42, 18 Nov 2026: debited at
    /// the legal action, against «اسناد تضمینی به نفع شرکت» — the memorandum account the item is in: <see cref="GuaranteeChequesForCompany"/>
    /// for a guarantee cheque, <see cref="GuaranteeNotesForCompany"/> for a guarantee note).
    /// </summary>
    GuaranteeChequesInLegal,

    /// <summary>«سفته انتظامی به نفع شرکت»: guarantee notes received (owner's table «دریافت سفته انتظامی»).</summary>
    GuaranteeNotesForCompany,

    /// <summary>«سفته های در جریان وصول»: notes at the bank for collection, with the bank account's تفصیل (owner's table «واگذاری سفته به بانک»).</summary>
    NotesInCollection,

    /// <summary>
    /// «وجوه در راه»: money on its way between two bank accounts of the company (owner's report no. 7, 20 Nov 2026): debited when the
    /// transfer cheque is issued («بدهکار: وجوه در راه، بستانکار: بانک انتقال دهنده»), credited when it is received («بدهکار: چک نزد
    /// صندوق، بستانکار: وجوه در راه»).
    /// </summary>
    FundsInTransit,

    /// <summary>
    /// «هزینه کارمزد خدمات بانکی»: one general expense account of the company (a معین or معین در معین among the financial expenses),
    /// debited with the bank's fee of a transfer (owner, 21 Nov 2026, answer to Q77: «مانند مطالبات سوخت شده یک حساب عمومی»).
    /// </summary>
    BankFees,

    /// <summary>
    /// «اسناد پرداختنی»: post-dated cheques and ordinary notes the company issued, with the beneficiary's تفصیل, until their due date
    /// (owner, 21 Nov 2026, answer to Q81: «حساب اسناد پرداختنی بستانکار تا سررسید چک»; his tables «پرداخت چک مدت دار» and «پرداخت سفته عادی»).
    /// </summary>
    NotesPayable,

    /// <summary>«چک انتظامی به عهده شرکت»: guarantee cheques the company issued (owner's table «پرداخت چک انتظامی»).</summary>
    GuaranteeChequesByCompany,

    /// <summary>«سفته انتظامی به عهده شرکت»: guarantee notes the company issued (owner's table «پرداخت سفته انتظامی»).</summary>
    GuaranteeNotesByCompany,

    /// <summary>
    /// «سود و زیان تسعیر نرخ ارز», without تفصیل: the difference between what a foreign-currency payment of a bank account or cash desk is
    /// worth at the day rate and what the currency leaves the account at, its weighted average (owner, 1 Dec 2026, answer to QV4: debited
    /// with a loss, credited with a gain; <see cref="ExchangeResults"/>).
    /// </summary>
    FxGainLoss,
}

/// <summary>
/// A cheque receipt that replaces a cheque: the old cheque and where it was when replaced. Since the owner's answer to Q62 (19 Nov
/// 2026) that is always «ابطال شده»; replacements recorded before it came straight from the cash desk, a bounce or the legal action.
/// </summary>
public sealed record Replacement(Instrument Old, InstrumentState From);

/// <summary>What reference-svc says about a ledger account (copy of the accounting system's chart).</summary>
/// <param name="Detail1Types">The types of تفصیل the account takes as its first تفصیل (set in the accounting system or on the chart
/// page); empty or null: the account has no تفصیل.</param>
public sealed record LedgerAccountFact(string Code, string Name, bool IsPostable, bool IsActive, IReadOnlyList<string>? Detail1Types = null)
{
    /// <summary>The account is one "with تفصیل": a voucher line on it names a تفصیل of one of its types.</summary>
    public bool TakesDetail => Detail1Types is { Count: > 0 };
}

/// <summary>What reference-svc says about a تفصیل account.</summary>
public sealed record LedgerDetailFact(string Code, string Name, string? Type, bool IsActive);

/// <summary>An account side taken from a purpose group, cash desk or bank account: its معین and تفصیل.</summary>
public sealed record LedgerSide(string? AccountCode, string? DetailCode);

/// <summary>One line (آرتیکل) of a voucher. A fixed account not set yet leaves <see cref="AccountCode"/> empty and names it in <see cref="Missing"/>.</summary>
/// <param name="ForeignAmount">For a foreign-currency amount: the amount in its currency (the line itself is in Rial).</param>
/// <param name="Editable">
/// The line's account comes from a purpose group («گروه بابت»), so the treasurer may change it before confirming the voucher; the
/// treasury's own lines (bank, cash desk, the template's fixed accounts) are locked (owner, 29 Nov 2026; <see cref="VoucherEditing"/>).
/// </param>
public sealed record VoucherLine(bool IsDebit, string? AccountCode, string? DetailCode, decimal AmountRial, string Description,
    FixedAccount? Missing = null, decimal? ForeignAmount = null, string? Currency = null, bool Editable = false);

/// <summary>A treasury voucher (سند حسابداری) as proposed by the system for one operation.</summary>
public sealed record Voucher(string Operation, FiscalDate Date, IReadOnlyList<VoucherLine> Lines)
{
    public decimal TotalDebit => Lines.Where(l => l.IsDebit).Sum(l => l.AmountRial);

    public decimal TotalCredit => Lines.Where(l => !l.IsDebit).Sum(l => l.AmountRial);

    /// <summary>Balanced and every line has its account.</summary>
    public bool IsComplete => TotalDebit == TotalCredit && Lines.All(l => l.AccountCode is not null);

    /// <summary>Some lines come from a purpose group and may be changed before the voucher is confirmed (owner, 29 Nov 2026).</summary>
    public bool IsEditable => Lines.Any(l => l.Editable);
}

/// <summary>A line the treasurer writes in place of the purpose-group lines of a proposed voucher (owner, 29 Nov 2026).</summary>
public sealed record EditedLine(bool IsDebit, string? AccountCode, string? DetailCode, decimal AmountRial, string? Description);

/// <summary>
/// Changing a proposed treasury voucher before it is confirmed (owner, 29 Nov 2026: «در اسناد پیش فرض خزانه داری آن حساب هایی که با
/// گروه بابت در سند تشخیص داده میشوند قابل ویرایش خواهد بود و حتی سطر های دیگر بدهکار و بستانکار بشرط اینکه تراز سند بهم نخورد … حسابهای
/// مربوط به خزانه مثلا بانک، صندوق و … قابل تغییر نخواهند بود»).
/// The lines that come from a purpose group are replaced by the treasurer's lines — as many as needed, debit or credit, on any account
/// of the chart that takes entries except the treasury's own accounts — and the treasury's lines stay as the system proposed them. The
/// voucher must balance. As in the old program's voucher rows under each receipt form (Lcash.mdb, Form_Po_vouch: every row needs an
/// account of the lowest level, its تفصیل when the account has one, a description and an amount; Form_D_Naghd, Po_vouch_Exit:
/// «سند موازنه نيست»).
/// </summary>
public static class VoucherEditing
{
    /// <param name="proposed">The voucher as the system proposes it now.</param>
    /// <param name="lines">The treasurer's lines in place of the proposed voucher's editable lines.</param>
    /// <param name="accounts">The chart's facts for the accounts named in <paramref name="lines"/> (missing: not in the chart).</param>
    /// <param name="details">The facts for the تفصیل named in <paramref name="lines"/> (missing: not in the list).</param>
    /// <param name="treasuryAccounts">The treasury's own ledger accounts: the template's fixed accounts and the accounts of the bank
    /// accounts, cash desks and petty cash funds. The accounts of the voucher's locked lines are added here.</param>
    public static Voucher Apply(Voucher proposed, IReadOnlyList<EditedLine> lines, IReadOnlyDictionary<string, LedgerAccountFact> accounts,
        IReadOnlyDictionary<string, LedgerDetailFact> details, IReadOnlySet<string> treasuryAccounts)
    {
        ArgumentNullException.ThrowIfNull(proposed);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(details);
        ArgumentNullException.ThrowIfNull(treasuryAccounts);
        Require(proposed.IsEditable, "Voucher.NotEditable", "This voucher has no line from a purpose group; it cannot be changed.");
        var locked = proposed.Lines.Where(l => !l.Editable).Select(l => l.AccountCode).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var original = proposed.Lines.Where(l => l.Editable).ToList();
        var written = new List<VoucherLine>();
        foreach (var line in lines)
        {
            written.Add(Check(line, accounts, details, treasuryAccounts, locked, original));
        }

        var result = new List<VoucherLine>();
        var placed = false;
        foreach (var l in proposed.Lines)
        {
            if (!l.Editable)
            {
                result.Add(l);
            }
            else if (!placed)
            {
                // The treasurer's lines take the place of the first purpose-group line, so the voucher reads in the same order.
                result.AddRange(written);
                placed = true;
            }
        }

        var voucher = proposed with { Lines = result };
        Require(voucher.TotalDebit == voucher.TotalCredit, "Voucher.Unbalanced",
            $"Debits ({voucher.TotalDebit}) and credits ({voucher.TotalCredit}) differ."); // «سند موازنه نيست»
        return voucher;
    }

    private static VoucherLine Check(EditedLine line, IReadOnlyDictionary<string, LedgerAccountFact> accounts, IReadOnlyDictionary<string, LedgerDetailFact> details,
        IReadOnlySet<string> treasury, HashSet<string> locked, List<VoucherLine> original)
    {
        var code = line.AccountCode?.Trim();
        Require(!string.IsNullOrEmpty(code), "Voucher.LineAccountRequired", "A line has no account."); // «سطر سند فاقد حساب معين است»
        var account = accounts.GetValueOrDefault(code!);
        Require(account is not null, "Voucher.AccountNotFound", $"Account {code} is not in the chart of accounts.");
        Require(account!.IsActive, "Voucher.AccountInactive", $"Account {code} is inactive.");
        Require(account.IsPostable, "Voucher.AccountNotPostable", $"Account {code} has a lower level."); // «سطح حساب نادرست است»
        Require(!treasury.Contains(account.Code) && !locked.Contains(account.Code), "Voucher.TreasuryAccount",
            $"Account {code} is a treasury account (bank, cash desk, petty cash or a template account); its lines are not changed by hand.");

        var detail = string.IsNullOrWhiteSpace(line.DetailCode) ? null : line.DetailCode.Trim();
        var allowed = account.Detail1Types ?? [];
        if (detail is null)
        {
            Require(allowed.Count == 0, "Voucher.DetailRequired", $"Account {code} needs a تفصیل."); // «سطر سند فاقد حساب تفصيل است»
        }
        else
        {
            var fact = details.GetValueOrDefault(detail);
            Require(fact is not null, "Voucher.DetailNotFound", $"تفصیل {detail} is not in the list.");
            Require(fact!.IsActive, "Voucher.DetailInactive", $"تفصیل {detail} is inactive.");
            Require(allowed.Count == 0 || (fact.Type is not null && allowed.Contains(fact.Type)), "Voucher.DetailTypeNotAllowed",
                $"A تفصیل of type '{fact.Type}' cannot be used with account {code}.");
        }

        Require(line.AmountRial > 0 && line.AmountRial == decimal.Truncate(line.AmountRial), "Voucher.LineAmountRequired",
            "Every line needs an amount in whole Rials."); // «سطر سند فاقد مبلغ است»
        var text = line.Description?.Trim();
        Require(!string.IsNullOrEmpty(text), "Voucher.LineDescriptionRequired", "Every line needs a description."); // «سطر سند فاقد شرح است»

        // A purpose-group line kept as it was keeps its foreign-currency amount; the treasurer's new lines are in Rial.
        var same = original.FirstOrDefault(o => o.IsDebit == line.IsDebit && o.AccountCode == account.Code && o.DetailCode == detail && o.AmountRial == line.AmountRial);
        return new VoucherLine(line.IsDebit, account.Code, detail, line.AmountRial, text!, null, same?.ForeignAmount, same?.Currency, Editable: true);
    }

    private static void Require(bool condition, string code, string message)
    {
        if (!condition)
        {
            throw new DomainException(code, message);
        }
    }
}

/// <summary>
/// A row the company adds to the template itself (owner, 30 Nov 2026: «حساب جدید»): a title and an account of the chart. No voucher rule
/// uses it until the owner says when it is debited and credited; the same account may be on other rows (his answer of 30 Nov 2026:
/// «حسابی که از قبل گردش دارد را نیز میتوان در شابلون باهمان شماره ثبت نمود»), the title may not (کنترل شرح تکراری).
/// </summary>
public sealed record TemplateRow(Guid Id, string Title, string Code);

/// <summary>The titles of the fixed accounts as the owner's template table names them; a row the company adds may not repeat one.</summary>
public static class FixedAccountTitles
{
    private static readonly Dictionary<FixedAccount, string> Titles = new()
    {
        [FixedAccount.ChequesInCashDesk] = "اسناد نزد صندوق",
        [FixedAccount.ChequesInCollection] = "چک‌های در جریان وصول",
        [FixedAccount.ProtestedCheques] = "اسناد واخواست شده",
        [FixedAccount.GuaranteeChequesForCompany] = "چک انتظامی به نفع شرکت",
        [FixedAccount.GuaranteeCounterpart] = "طرف حساب انتظامی",
        [FixedAccount.BadDebts] = "مطالبات سوخت شده",
        [FixedAccount.ProtestedChequesInLegal] = "اسناد واخواست شده حقوقی شده",
        [FixedAccount.GuaranteeChequesInLegal] = "اسناد تضمینی حقوقی شده به نفع شرکت",
        [FixedAccount.GuaranteeNotesForCompany] = "سفته انتظامی به نفع شرکت",
        [FixedAccount.NotesInCollection] = "سفته‌های در جریان وصول",
        [FixedAccount.FundsInTransit] = "وجوه در راه",
        [FixedAccount.BankFees] = "هزینه کارمزد خدمات بانکی",
        [FixedAccount.NotesPayable] = "اسناد پرداختنی",
        [FixedAccount.GuaranteeChequesByCompany] = "چک انتظامی به عهده شرکت",
        [FixedAccount.GuaranteeNotesByCompany] = "سفته انتظامی به عهده شرکت",
        [FixedAccount.FxGainLoss] = "سود و زیان تسعیر نرخ ارز",
    };

    public static string Of(FixedAccount account) => Titles.GetValueOrDefault(account, account.ToString());
}

/// <summary>
/// The company's codes for the fixed accounts (one per company; Basic Information page «شابلون اسناد خزانه داری») and the rows it adds
/// itself. Owner, 30 Nov 2026: «حساب جدید»، «ویرایش» and «حذف»; **an account with turnover** (گردش: it is on a confirmed treasury voucher)
/// **is neither changed nor removed** — «ویرایش و حذف زمانی قابل استفاده خواهد بود که حساب گردش نداشته باشد». Removing a fixed account
/// leaves it «تعیین نشده» (the vouchers need the row); removing an added row deletes it.
/// </summary>
public sealed class VoucherTemplate
{
    public const int MaxTitleLength = 150;

    private readonly Dictionary<FixedAccount, string> _accounts;
    private readonly List<TemplateRow> _rows;

    public VoucherTemplate(IReadOnlyDictionary<FixedAccount, string>? accounts = null, IEnumerable<TemplateRow>? rows = null)
    {
        _accounts = new(accounts ?? new Dictionary<FixedAccount, string>());
        _rows = [.. rows ?? []];
    }

    public IReadOnlyDictionary<FixedAccount, string> Accounts => _accounts;

    /// <summary>The rows the company added, in the order they were added.</summary>
    public IReadOnlyList<TemplateRow> Rows => _rows;

    public string? CodeOf(FixedAccount account) => _accounts.GetValueOrDefault(account);

    /// <summary>
    /// Sets (or with an empty code clears) a fixed account; it must be an active account without a lower level. An account with
    /// turnover stays (<paramref name="currentHasTurnover"/>: the account set now is on a confirmed voucher).
    /// </summary>
    public void Set(FixedAccount account, string? code, LedgerAccountFact? fact, bool currentHasTurnover = false)
    {
        if (!Enum.IsDefined(account))
        {
            throw new DomainException("VoucherTemplate.UnknownAccount", "Unknown template account.");
        }

        var current = CodeOf(account);
        var wanted = string.IsNullOrWhiteSpace(code) ? null : code.Trim();
        if (wanted == current)
        {
            return;
        }

        Require(current is null || !currentHasTurnover, "VoucherTemplate.AccountHasTurnover", $"Account {current} has turnover; it is neither changed nor removed.");
        if (wanted is null)
        {
            _accounts.Remove(account);
            return;
        }

        _accounts[account] = Checked(fact);
    }

    /// <summary>«حساب جدید»: a row with its own title (not one already on the template) and an account of the chart.</summary>
    public TemplateRow AddRow(Guid id, string? title, LedgerAccountFact? fact)
    {
        var row = new TemplateRow(id, ValidTitle(title, null), Checked(fact));
        _rows.Add(row);
        return row;
    }

    /// <summary>«ویرایش» of an added row; refused once its account has turnover, unless nothing changes.</summary>
    public void EditRow(Guid id, string? title, LedgerAccountFact? fact, bool hasTurnover)
    {
        var i = IndexOf(id);
        var before = _rows[i];
        var name = ValidTitle(title, id);
        var code = Checked(fact);
        if (name == before.Title && code == before.Code)
        {
            return;
        }

        Require(!hasTurnover, "VoucherTemplate.AccountHasTurnover", $"Account {before.Code} has turnover; it is neither changed nor removed.");
        _rows[i] = before with { Title = name, Code = code };
    }

    /// <summary>«حذف» of an added row; refused once its account has turnover.</summary>
    public void RemoveRow(Guid id, bool hasTurnover)
    {
        var i = IndexOf(id);
        Require(!hasTurnover, "VoucherTemplate.AccountHasTurnover", $"Account {_rows[i].Code} has turnover; it is neither changed nor removed.");
        _rows.RemoveAt(i);
    }

    public TemplateRow? Row(Guid id) => _rows.FirstOrDefault(r => r.Id == id);

    private int IndexOf(Guid id)
    {
        var i = _rows.FindIndex(r => r.Id == id);
        Require(i >= 0, "VoucherTemplate.RowNotFound", "This row of the template was not found.");
        return i;
    }

    private string ValidTitle(string? title, Guid? self)
    {
        var name = PersianText.Clean(title);
        Require(name.Length > 0, "VoucherTemplate.TitleRequired", "The title (شرح) of the account is required.");
        Require(name.Length <= MaxTitleLength, "VoucherTemplate.TitleTooLong", $"A title has at most {MaxTitleLength} characters.");
        var key = PersianText.Key(name);
        var taken = Enum.GetValues<FixedAccount>().Any(a => PersianText.Key(FixedAccountTitles.Of(a)) == key)
            || _rows.Any(r => r.Id != self && PersianText.Key(r.Title) == key);
        Require(!taken, "VoucherTemplate.TitleTaken", $"'{name}' is already a title of the template.");
        return name;
    }

    private static string Checked(LedgerAccountFact? fact)
    {
        Require(fact is not null, "VoucherTemplate.AccountNotFound", "The account is not in the chart of accounts.");
        Require(fact!.IsActive, "VoucherTemplate.AccountInactive", $"Account {fact.Code} is inactive.");
        Require(fact.IsPostable, "VoucherTemplate.AccountNotPostable", $"Account {fact.Code} has a lower level; choose the lower-level account.");
        return fact.Code;
    }

    private static void Require(bool condition, string code, string message)
    {
        if (!condition)
        {
            throw new DomainException(code, message);
        }
    }
}

/// <summary>
/// Vouchers of receipts and of the steps of received cheques, from the owner's template table (docs/domain/posting-rules.md) and his
/// answers of 15 Nov 2026: money paid straight into a bank account is debited to the bank account's معین with its تفصیل; cheques at the
/// bank for collection go to one account «چک های در جریان وصول» with the bank account's تفصیل.
/// </summary>
public static class ReceiptVouchers
{
    /// <summary>
    /// Cash: Dr cash desk (its تفصیل) / Cr purpose group (payer). Bank deposit: Dr bank account (its تفصیل) / Cr purpose group (payer).
    /// Cheques: Dr «اسناد نزد صندوق» (payer) / Cr purpose group (payer); guarantee cheques: Dr «چک انتظامی به نفع شرکت» / Cr «طرف حساب
    /// انتظامی» (payer on both sides). Notes (owner's table «دریافت سفته عادی» and «دریافت سفته انتظامی»): the same, with «سفته انتظامی به
    /// نفع شرکت» for guarantee notes.
    /// </summary>
    /// <param name="account">The cash desk or bank account of a cash or bank receipt; null for cheques.</param>
    /// <param name="replacement">A replacement (تعویض). The old cheque was cancelled first (owner's answer to Q62, 19 Nov 2026), and its
    /// cancellation moved it to «مطالبات سوخت شده» (his voucher table, «ابطال چک دریافتنی»), so the replacement takes it out of there:
    /// Dr «اسناد نزد صندوق» for each new cheque / Cr «مطالبات سوخت شده» for the old cheque; a difference in amount (answer to Q31) goes to
    /// the purpose group, with the payer (confirmed by the owner, 20 Nov 2026, answer to Q64). A replacement recorded before that rule credits the
    /// account the old cheque was in («اسناد نزد صندوق», «اسناد واخواست شده», «اسناد واخواست شده حقوقی شده»).</param>
    public static Voucher ForReceipt(Receipt receipt, IReadOnlyList<Instrument> instruments, LedgerSide? account, string? purposeGroupAccount, VoucherTemplate template,
        Replacement? replacement = null)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        ArgumentNullException.ThrowIfNull(template);
        var payer = receipt.Payer.DetailCode;
        var lines = new List<VoucherLine>();
        var title = $"{receipt.Purpose} – {receipt.Payer.DisplayName}";
        if (replacement is not null)
        {
            var old = replacement.Old;
            foreach (var i in instruments)
            {
                var (foreign, currency) = Foreign(i);
                lines.Add(Fixed(true, template, FixedAccount.ChequesInCashDesk, payer, i.Amount.ToRial(),
                    $"{receipt.Purpose} – چک {i.Number} {i.BankName} سررسید {i.DueDate?.ToJalaliString()} – تعویض چک {old.Number} – {receipt.Payer.DisplayName}", foreign, currency));
            }

            var (oldForeign, oldCurrency) = Foreign(old);
            lines.Add(Fixed(false, template, AccountOf(replacement.From),
                payer, old.Amount.ToRial(), Text(old, "تعویض"), oldForeign, oldCurrency));
            var difference = instruments.Sum(i => i.Amount.ToRial()) - old.Amount.ToRial();
            if (difference != 0)
            {
                lines.Add(new VoucherLine(difference < 0, purposeGroupAccount, payer, Math.Abs(difference), $"{title} – تفاوت مبلغ تعویض چک {old.Number}", Editable: true));
            }

            return new Voucher($"تعویض چک – رسید {receipt.Number}", receipt.Date, lines);
        }

        if (receipt.Kind is ReceiptKind.Instruments or ReceiptKind.Notes)
        {
            foreach (var i in instruments)
            {
                // Owner's report no. 6, item 4: the purpose chosen on the receipt is written, as it is, in the description of each cheque.
                var text = $"{receipt.Purpose} – {Name(i)} – {receipt.Payer.DisplayName}";
                var (foreign, currency) = Foreign(i);
                if (i.Kind.IsGuarantee())
                {
                    lines.Add(Fixed(true, template, GuaranteeAccount(i), payer, i.Amount.ToRial(), text, foreign, currency));
                    lines.Add(Fixed(false, template, FixedAccount.GuaranteeCounterpart, payer, i.Amount.ToRial(), text, foreign, currency));
                }
                else
                {
                    lines.Add(Fixed(true, template, FixedAccount.ChequesInCashDesk, payer, i.Amount.ToRial(), text, foreign, currency));
                    lines.Add(new VoucherLine(false, purposeGroupAccount, payer, i.Amount.ToRial(), $"{title} – {Word(i)} {i.Number}", null, foreign, currency, Editable: true));
                }
            }

            return new Voucher(Operation(receipt), receipt.Date, lines);
        }

        var amount = receipt.TotalRial;
        decimal? fx = receipt.Amount is { IsRial: false } m ? m.Amount : null;
        var cur = fx is null ? null : receipt.Amount!.Currency;
        lines.Add(new VoucherLine(true, account?.AccountCode, account?.DetailCode, amount, title, null, fx, cur));
        lines.Add(new VoucherLine(false, purposeGroupAccount, payer, amount, title, null, fx, cur, Editable: true));
        return new Voucher(Operation(receipt), receipt.Date, lines);
    }

    /// <summary>
    /// «واگذاری چک به بانک»: Dr «چک های در جریان وصول» (bank account's تفصیل) / Cr «اسناد نزد صندوق» (payer). «واگذاری سفته به بانک»: the
    /// same with «سفته های در جریان وصول» (owner's table; steps of a note after receipt, owner, 16 Nov 2026).
    /// </summary>
    public static Voucher ForDeposit(Instrument cheque, LedgerSide bank, FiscalDate date, VoucherTemplate template) =>
        Pair($"واگذاری {Word(cheque)} به بانک", cheque, date,
            Fixed(true, template, InCollection(cheque), bank.DetailCode, cheque.Amount.ToRial(), Text(cheque, "واگذاری")),
            Fixed(false, template, FixedAccount.ChequesInCashDesk, cheque.Counterparty.DetailCode, cheque.Amount.ToRial(), Text(cheque, "واگذاری")));

    /// <summary>«اعلام وصول چک واگذاری توسط بانک»: Dr bank account (its تفصیل) / Cr «چک های در جریان وصول» (bank account's تفصیل).</summary>
    public static Voucher ForCleared(Instrument cheque, LedgerSide bank, FiscalDate date, VoucherTemplate template) =>
        Pair($"اعلام وصول {Word(cheque)} توسط بانک", cheque, date,
            new VoucherLine(true, bank.AccountCode, bank.DetailCode, cheque.Amount.ToRial(), Text(cheque, "وصول")),
            Fixed(false, template, InCollection(cheque), bank.DetailCode, cheque.Amount.ToRial(), Text(cheque, "وصول")));

    /// <summary>«برگشت چک واگذاری توسط بانک»: Dr «اسناد واخواست شده» (payer) / Cr «چک های در جریان وصول» (bank account's تفصیل).</summary>
    public static Voucher ForBounced(Instrument cheque, LedgerSide bank, FiscalDate date, VoucherTemplate template) =>
        Pair($"{Bounce(cheque)} {Word(cheque)} توسط بانک", cheque, date,
            Fixed(true, template, FixedAccount.ProtestedCheques, cheque.Counterparty.DetailCode, cheque.Amount.ToRial(), Text(cheque, Bounce(cheque))),
            Fixed(false, template, InCollection(cheque), bank.DetailCode, cheque.Amount.ToRial(), Text(cheque, Bounce(cheque))));

    /// <summary>
    /// The voucher of one step of a received cheque (owner's item 14 and his voucher table; one voucher per cheque, answer to Q35). Null for
    /// steps without a voucher here: receiving and replacing (on their receipt); registering in Sayad, which only changes the latest
    /// status (owner's answer to Q37, 18 Nov 2026).
    /// </summary>
    /// <param name="bank">The company bank account of the step (deposit, collected, returned, bounced from the bank).</param>
    /// <param name="endorsement">Endorsement and its return: the payment purpose group's account and the receiver's تفصیل.</param>
    /// <param name="receiptAccount">
    /// Return to the payer, and handing an ordinary note back to its obligor («استرداد»): the account the receipt credited (its purpose
    /// group's account, «بدهکاران»).
    /// </param>
    public static Voucher? ForStep(Instrument cheque, int step, LedgerSide bank, LedgerSide? endorsement, VoucherTemplate template, string? receiptAccount = null)
    {
        ArgumentNullException.ThrowIfNull(cheque);
        ArgumentNullException.ThrowIfNull(bank);
        if (cheque.Direction != InstrumentDirection.Received || step < 1 || step > cheque.History.Count)
        {
            return null;
        }

        var e = cheque.History[step - 1];
        var payer = cheque.Counterparty.DetailCode;
        var amount = cheque.Amount.ToRial();
        switch (e.Action)
        {
            case InstrumentAction.DepositForCollection:
                return ForDeposit(cheque, bank, e.Date, template);
            case InstrumentAction.RecordCleared:
                return ForCleared(cheque, bank, e.Date, template);
            case InstrumentAction.RecordBounced when e.From == InstrumentState.ReturnedFromBank:
                return Pair($"{Bounce(cheque)} {Word(cheque)} (پس از عودت از بانک)", cheque, e.Date,
                    Fixed(true, template, FixedAccount.ProtestedCheques, payer, amount, Text(cheque, $"{Bounce(cheque)} – {Notice(cheque)} {e.Reference}")),
                    Fixed(false, template, FixedAccount.ChequesInCashDesk, payer, amount, Text(cheque, $"{Bounce(cheque)} – {Notice(cheque)} {e.Reference}")));
            case InstrumentAction.RecordBounced:
                return ForBounced(cheque, bank, e.Date, template) is { } b ? b with { Lines = [.. b.Lines.Select(l => l with { Description = $"{l.Description} – {Notice(cheque)} {e.Reference}" })] } : null;
            case InstrumentAction.ReturnFromBank:
                return Pair($"عودت {Word(cheque)} واگذاری توسط بانک", cheque, e.Date,
                    Fixed(true, template, FixedAccount.ChequesInCashDesk, payer, amount, Text(cheque, "عودت از بانک")),
                    Fixed(false, template, InCollection(cheque), bank.DetailCode, amount, Text(cheque, "عودت از بانک")));
            case InstrumentAction.ReturnToIssuer when cheque.Kind == InstrumentKind.GuaranteeNote:
                // «استرداد» of a guarantee or trust note takes it out of the off-balance accounts, as its cancellation does
                // (owner's table «ابطال چک / سفته انتظامی دریافتی نزد صندوق»; confirmed by the owner, 16 Nov 2026, answer to QN14).
                return Pair("استرداد سفته انتظامی دریافتی", cheque, e.Date,
                    Fixed(true, template, FixedAccount.GuaranteeCounterpart, payer, amount, Text(cheque, "استرداد")),
                    Fixed(false, template, FixedAccount.GuaranteeNotesForCompany, payer, amount, Text(cheque, "استرداد")));
            case InstrumentAction.ReturnToIssuer when cheque.Kind == InstrumentKind.PromissoryNote:
                // Owner, 16 Nov 2026 (answer to QN14): handing an ordinary note back debits «بدهکاران» — the account its receipt credited,
                // with the obligor's تفصیل — and credits «اسناد نزد صندوق / اسناد دریافتنی», where the note is (a note at the bank comes
                // back first: Dr «اسناد دریافتنی» / Cr «سفته های در جریان وصول»).
                return Pair("استرداد سفته به متعهد", cheque, e.Date,
                    new VoucherLine(true, receiptAccount, payer, amount, Text(cheque, "استرداد"), Editable: true),
                    Fixed(false, template, FixedAccount.ChequesInCashDesk, payer, amount, Text(cheque, "استرداد")));
            case InstrumentAction.Cancel:
                var text = Text(cheque, $"ابطال – دستور {e.Reference} مورخ {e.Details?.DocumentDate?.ToJalaliString()}");
                return cheque.Kind.IsGuarantee()
                    ? Pair($"ابطال {Word(cheque)} انتظامی دریافتی", cheque, e.Date,
                        Fixed(true, template, FixedAccount.GuaranteeCounterpart, payer, amount, text),
                        Fixed(false, template, GuaranteeAccountOf(cheque, e.From), payer, amount, text))
                    : Pair($"ابطال {Word(cheque)} دریافتنی", cheque, e.Date,
                        Fixed(true, template, FixedAccount.BadDebts, payer, amount, text),
                        Fixed(false, template, AccountOf(e.From), payer, amount, text));
            case InstrumentAction.SendToLegal:
                // Owner's answer to Q38 (18 Nov 2026): Dr «اسناد واخواست شده حقوقی شده» / Cr «اسناد واخواست شده»; for a cheque that was
                // still in the cash desk, Cr «اسناد نزد صندوق». The payer's تفصیل on both sides.
                // A guarantee cheque or note (answer to Q42): Dr «اسناد تضمینی حقوقی شده به نفع شرکت» / Cr «اسناد تضمینی به نفع شرکت»,
                // which is the memorandum account the item was received into: «چک انتظامی به نفع شرکت» for a guarantee cheque,
                // «سفته انتظامی به نفع شرکت» for a guarantee note (owner's table «دریافت سفته انتظامی», 16 Nov 2026).
                var legal = Text(cheque, "اقدام حقوقی");
                return cheque.Kind.IsGuarantee()
                    ? Pair($"اقدام حقوقی {Word(cheque)} تضمینی", cheque, e.Date,
                        Fixed(true, template, FixedAccount.GuaranteeChequesInLegal, payer, amount, legal),
                        Fixed(false, template, GuaranteeAccount(cheque), payer, amount, legal))
                    : Pair($"اقدام حقوقی {Word(cheque)}", cheque, e.Date,
                        Fixed(true, template, FixedAccount.ProtestedChequesInLegal, payer, amount, legal),
                        Fixed(false, template, AccountOf(e.From), payer, amount, legal));
            case InstrumentAction.ReturnFromLegal:
                // Answer to Q38 (2): the cheque became collectable and is back in the cash desk like a new cheque, so it leaves the
                // legal account: Dr «اسناد نزد صندوق» / Cr «اسناد واخواست شده حقوقی شده» (guarantee items: between their two accounts).
                // Confirmed by the owner (answer to Q43, 18 Nov 2026).
                var handed = Text(cheque, "تحویل به صندوق پس از اقدام حقوقی");
                return cheque.Kind.IsGuarantee()
                    ? Pair($"تحویل {Word(cheque)} تضمینی به صندوق پس از اقدام حقوقی", cheque, e.Date,
                        Fixed(true, template, GuaranteeAccount(cheque), payer, amount, handed),
                        Fixed(false, template, FixedAccount.GuaranteeChequesInLegal, payer, amount, handed))
                    : Pair($"تحویل {Word(cheque)} به صندوق پس از اقدام حقوقی", cheque, e.Date,
                        Fixed(true, template, FixedAccount.ChequesInCashDesk, payer, amount, handed),
                        Fixed(false, template, FixedAccount.ProtestedChequesInLegal, payer, amount, handed));
            case InstrumentAction.ReturnToIssuer:
                // Owner's table «عودت چک‌های نزد صندوق»: Dr «بدهکاران یا ...» (payer) / Cr «اسناد نزد صندوق» (payer). The debit is the account
                // the receipt credited, so the return takes the receipt's entry back (open question Q41). A guarantee cheque leaves the
                // memorandum accounts as in «ابطال چک انتظامی دریافتی».
                var back = Text(cheque, "عودت از صندوق");
                return cheque.Kind.IsGuarantee()
                    ? Pair("عودت چک انتظامی دریافتی به پرداخت‌کننده", cheque, e.Date,
                        Fixed(true, template, FixedAccount.GuaranteeCounterpart, payer, amount, back),
                        Fixed(false, template, FixedAccount.GuaranteeChequesForCompany, payer, amount, back))
                    : Pair("عودت چک نزد صندوق", cheque, e.Date,
                        new VoucherLine(true, receiptAccount, payer, amount, back, Editable: true),
                        Fixed(false, template, FixedAccount.ChequesInCashDesk, payer, amount, back));
            case InstrumentAction.Endorse:
                // Owner, 19 Nov 2026: the step is called «ثبت انتقال (خرج چک)» for a cheque (it is transferred in Sayad); a note is «خرج سفته».
                // Dr the payment purpose group's account · receiver / Cr «اسناد نزد صندوق» · payer (manual «خرج چک»; template row added).
                var spend = cheque.Kind.IsNote() ? "خرج" : "ثبت انتقال (خرج)";
                return Pair(cheque.Kind.IsNote() ? "خرج سفته" : "ثبت انتقال چک (خرج چک)", cheque, e.Date,
                    new VoucherLine(true, endorsement?.AccountCode, endorsement?.DetailCode, amount, Text(cheque, $"{spend} به {e.Details?.PartyName} – {e.Details?.Purpose}"), Editable: true),
                    Fixed(false, template, FixedAccount.ChequesInCashDesk, payer, amount, Text(cheque, $"{spend} به {e.Details?.PartyName}")));
            case InstrumentAction.RecordEndorsementReturned:
                return Pair($"برگشت {Word(cheque)} خرج شده", cheque, e.Date,
                    Fixed(true, template, FixedAccount.ProtestedCheques, payer, amount, Text(cheque, $"برگشت خرج – {Notice(cheque)} {e.Reference}")),
                    new VoucherLine(false, endorsement?.AccountCode, endorsement?.DetailCode, amount, Text(cheque, $"برگشت خرج – {Notice(cheque)} {e.Reference}"), Editable: true));
            default:
                return null;
        }
    }

    /// <summary>
    /// The fixed account a received cheque is kept in while the company holds it: «اسناد واخواست شده حقوقی شده» in legal action,
    /// «اسناد واخواست شده» once bounced, otherwise «اسناد نزد صندوق» (in the cash desk, registered in Sayad or back from the bank). The
    /// next step that takes the cheque out (cancellation, legal action) credits it. A cancelled cheque sits in «مطالبات سوخت شده»
    /// (its cancellation's debit), which its replacement credits (owner's answer to Q62).
    /// </summary>
    public static FixedAccount AccountOf(InstrumentState? state) => state switch
    {
        InstrumentState.InLegal => FixedAccount.ProtestedChequesInLegal,
        InstrumentState.Bounced => FixedAccount.ProtestedCheques,
        InstrumentState.Cancelled => FixedAccount.BadDebts,
        _ => FixedAccount.ChequesInCashDesk,
    };

    /// <summary>
    /// The memorandum account a guarantee cheque or note is kept in: in legal action its own account (answer to Q42), otherwise the
    /// account it was received into (cheques and notes each have theirs).
    /// </summary>
    public static FixedAccount GuaranteeAccountOf(Instrument item, InstrumentState? state)
    {
        ArgumentNullException.ThrowIfNull(item);
        return state == InstrumentState.InLegal ? FixedAccount.GuaranteeChequesInLegal : GuaranteeAccount(item);
    }

    private static Voucher Pair(string operation, Instrument cheque, FiscalDate date, VoucherLine debit, VoucherLine credit)
    {
        ArgumentNullException.ThrowIfNull(cheque);
        var (foreign, currency) = Foreign(cheque);
        return new Voucher(operation, date, [debit with { ForeignAmount = foreign, Currency = currency }, credit with { ForeignAmount = foreign, Currency = currency }]);
    }

    private static VoucherLine Fixed(bool debit, VoucherTemplate t, FixedAccount account, string? detail, decimal amount, string text, decimal? foreign = null, string? currency = null) =>
        t.CodeOf(account) is { } code
            ? new VoucherLine(debit, code, detail, amount, text, null, foreign, currency)
            : new VoucherLine(debit, null, detail, amount, text, account, foreign, currency);

    private static (decimal? Amount, string? Currency) Foreign(Instrument i) => i.Amount.IsRial ? (null, null) : (i.Amount.Amount, i.Amount.Currency);

    private static string Text(Instrument i, string step) => $"{step} {Name(i)} – {i.Counterparty.DisplayName}";

    private static string Word(Instrument i) => i.Kind.IsNote() ? "سفته" : "چک";

    /// <summary>A cheque the bank does not pay is «برگشت»; a note is protested («واخواست»).</summary>
    private static string Bounce(Instrument i) => i.Kind.IsNote() ? "واخواست" : "برگشت";

    /// <summary>The bank's paper for an unpaid cheque is «گواهی عدم پرداخت» (owner, 18 Nov 2026); a note has its notice («اعلامیه»).</summary>
    private static string Notice(Instrument i) => i.Kind.IsNote() ? "اعلامیه" : "گواهی عدم پرداخت";

    /// <summary>Owner's table: «چک های در جریان وصول» for cheques at the bank, «سفته های در جریان وصول» for notes.</summary>
    private static FixedAccount InCollection(Instrument i) => i.Kind.IsNote() ? FixedAccount.NotesInCollection : FixedAccount.ChequesInCollection;

    /// <summary>«چک 123 بانک ملت سررسید 1405/09/30», «سفته 456 سررسید 1405/11/30», «سفته 789 عندالمطالبه».</summary>
    private static string Name(Instrument i)
    {
        var due = i.Details.OnDemand ? "عندالمطالبه" : $"سررسید {i.DueDate?.ToJalaliString()}";
        return i.Kind.IsNote() ? $"سفته {i.Number} {due}" : $"چک {i.Number} {i.BankName} {due}";
    }

    /// <summary>Owner's table: «چک انتظامی به نفع شرکت» for guarantee cheques, «سفته انتظامی به نفع شرکت» for guarantee notes.</summary>
    private static FixedAccount GuaranteeAccount(Instrument i) =>
        i.Kind.IsNote() ? FixedAccount.GuaranteeNotesForCompany : FixedAccount.GuaranteeChequesForCompany;

    /// <summary>The operation's name without the receipt number (the form's preview, before a number is taken).</summary>
    public static string OperationName(ReceiptKind kind) => kind switch
    {
        ReceiptKind.Cash => "دریافت نقدی",
        ReceiptKind.BankDeposit => "واریز به حساب",
        ReceiptKind.Notes => "دریافت سفته",
        ReceiptKind.CardDeposit => "واریز به کارت بانک",
        _ => "دریافت چک",
    };

    private static string Operation(Receipt r) => $"{OperationName(r.Kind)} – رسید {r.Number}";
}

/// <summary>What a voucher records: a receipt, or one step of a received cheque (deposit, cleared, bounced).</summary>
public enum VoucherSource
{
    Receipt,
    ChequeStep,

    /// <summary>
    /// A transfer between two bank accounts of the company: step 0 is the voucher of an electronic transfer, or of the payment side of
    /// a cheque transfer («انتقال دهنده»); step 1 the voucher of its receipts side («انتقال گیرنده»); step 2 the maturity of a post-dated
    /// cheque; steps 3 and 4 the payer's and the receiver's side of a cancelled cheque.
    /// </summary>
    Transfer,

    /// <summary>A payment sheet («برگ پرداخت»): cheques, cash or notes paid on an approved payment request; step 0.</summary>
    Payment,

    /// <summary>A petty cash statement («ثبت پرداخت های تنخواه گردان»); step 0.</summary>
    PettyCash,
}

/// <summary>
/// A voucher the treasurer confirmed (owner, 15 Nov 2026: "one voucher for each receipt or operation, Treasurer confirms"). Its lines
/// are kept as confirmed, so a later change of an account code does not change it; it is sent to the accounting system once connected.
/// One voucher per receipt or per cheque step.
/// </summary>
public sealed class ConfirmedVoucher : AggregateRoot<Guid>
{
    private ConfirmedVoucher(Guid id, VoucherSource source, Guid sourceId, int step, Voucher voucher, string confirmedBy, DateTimeOffset confirmedAt)
        : base(id)
    {
        (Source, SourceId, Step, Voucher, ConfirmedBy, ConfirmedAt) = (source, sourceId, step, voucher, confirmedBy, confirmedAt);
    }

    public VoucherSource Source { get; }

    /// <summary>The receipt's or the cheque's id.</summary>
    public Guid SourceId { get; }

    /// <summary>0 for a receipt; for a cheque the number of the step in its history (1 = received).</summary>
    public int Step { get; }

    public Voucher Voucher { get; }

    public int FiscalYear => Voucher.Date.JalaliYear;

    public string ConfirmedBy { get; }

    public DateTimeOffset ConfirmedAt { get; }

    /// <summary>Only a complete voucher is confirmed: every line has its account and debits equal credits.</summary>
    /// <param name="edited">The treasurer changed the purpose-group lines (<see cref="VoucherEditing"/>); told to the accounting side in the event.</param>
    public static ConfirmedVoucher Confirm(Guid id, VoucherSource source, Guid sourceId, int step, Voucher voucher, string userId, DateTimeOffset at, bool edited = false)
    {
        ArgumentNullException.ThrowIfNull(voucher);
        if (voucher.Lines.Count == 0 || !voucher.IsComplete)
        {
            throw new DomainException("Voucher.Incomplete", "Set the missing accounts in «شابلون اسناد خزانه داری» before confirming.");
        }

        if (string.IsNullOrWhiteSpace(userId))
        {
            throw new DomainException("Voucher.UserRequired", "User is required.");
        }

        var v = new ConfirmedVoucher(id, source, sourceId, step, voucher, userId, at);
        v.Raise(new VoucherConfirmed(id, source, sourceId, step, voucher.Operation, voucher.Date, voucher.TotalDebit, userId, edited));
        return v;
    }

    public static ConfirmedVoucher Restore(Guid id, VoucherSource source, Guid sourceId, int step, Voucher voucher, string confirmedBy, DateTimeOffset confirmedAt, long version)
    {
        var v = new ConfirmedVoucher(id, source, sourceId, step, voucher, confirmedBy, confirmedAt);
        v.SetLoadedVersion(version);
        return v;
    }
}

public sealed record VoucherConfirmed(Guid VoucherId, VoucherSource Source, Guid SourceId, int Step, string Operation, FiscalDate Date, decimal Total, string UserId,
    bool Edited = false) : DomainEvent;
