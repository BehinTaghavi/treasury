using Treasury.BuildingBlocks.Domain;
using Treasury.Cashflow.Domain.Instruments;
using Treasury.Cashflow.Domain.Payments;

namespace Treasury.Cashflow.Domain.Vouchers;

/// <summary>
/// Vouchers of payment sheets, from the owner's template table («شابلون اسناد خزانه داری», docs/domain/posting-rules.md), one pair of lines per
/// cheque or note:
/// <list type="bullet">
/// <item>«پرداخت نقدی»: Dr purpose group (beneficiary) / Cr cash desk (its holder, «صندوقدار»).</item>
/// <item>«پرداخت چک نقدی»: Dr purpose group (beneficiary) / Cr the bank account's معین (the bank account's تفصیل).</item>
/// <item>«پرداخت چک مدت دار»: Dr purpose group (beneficiary) / Cr «اسناد پرداختنی» (beneficiary).</item>
/// <item>«پرداخت سفته عادی»: Dr purpose group (beneficiary) / Cr «اسناد پرداختنی» (beneficiary).</item>
/// <item>«پرداخت چک انتظامی» / «پرداخت سفته انتظامی»: Dr «طرف حساب انتظامی» (beneficiary) / Cr «چک (سفته) انتظامی به عهده شرکت» (beneficiary).</item>
/// </list>
/// The table's second تفصیل of «اسناد پرداختنی» (the bank) and the rows of a bank account with a backup account («حساب پشتیبان») follow when
/// vouchers carry a second تفصیل and backup accounts are drawn on (open questions QP).
/// </summary>
public static class PaymentVouchers
{
    /// <param name="cashDesk">Cash: the cash desk's معین and its holder's تفصیل.</param>
    /// <param name="banks">Cheques: each bank account's معین and تفصیل, by id.</param>
    public static Voucher ForPayment(Payment payment, IReadOnlyList<Instrument> instruments, LedgerSide? cashDesk, IReadOnlyDictionary<Guid, LedgerSide>? banks,
        string? purposeGroupAccount, VoucherTemplate template)
    {
        ArgumentNullException.ThrowIfNull(payment);
        ArgumentNullException.ThrowIfNull(instruments);
        ArgumentNullException.ThrowIfNull(template);
        var beneficiary = payment.Beneficiary.DetailCode;
        var title = $"{payment.Purpose} – {payment.Beneficiary.DisplayName} – درخواست وجه {payment.RequestNumber}";
        var lines = new List<VoucherLine>();
        if (!payment.Extras.IsEmpty)
        {
            return WithExtras(payment, instruments, cashDesk, banks, purposeGroupAccount, template, title);
        }

        if (payment.Kind == PaymentKind.Transfer)
        {
            // Dr the purpose group with the beneficiary / Cr the bank account paid from (QE11).
            var amount = payment.TotalRial;
            decimal? fx = payment.Amount is { IsRial: false } m ? m.Amount : null;
            var cur = fx is null ? null : payment.Currency;
            var text = $"{TransferName(payment)} – {title}";
            var bank = payment.BankAccountId is { } paidFrom && banks is not null && banks.TryGetValue(paidFrom, out var b) ? b : null;
            lines.Add(new VoucherLine(true, purposeGroupAccount, beneficiary, amount, text, null, fx, cur));
            lines.Add(new VoucherLine(false, bank?.AccountCode, bank?.DetailCode, amount, text, null, fx, cur));
            return new Voucher(Operation(payment), payment.Date, lines);
        }

        if (payment.Kind == PaymentKind.Cash)
        {
            var amount = payment.TotalRial;
            decimal? fx = payment.Amount is { IsRial: false } m ? m.Amount : null;
            var cur = fx is null ? null : payment.Currency;
            lines.Add(new VoucherLine(true, purposeGroupAccount, beneficiary, amount, title, null, fx, cur));
            lines.Add(new VoucherLine(false, cashDesk?.AccountCode, cashDesk?.DetailCode, amount, title, null, fx, cur));
            return new Voucher(Operation(payment), payment.Date, lines);
        }

        foreach (var i in instruments)
        {
            var text = $"{Name(i)} – {title}";
            var rial = i.Amount.ToRial();
            decimal? fx = i.Amount.IsRial ? null : i.Amount.Amount;
            var cur = fx is null ? null : i.Amount.Currency;
            if (i.Kind.IsGuarantee())
            {
                lines.Add(Fixed(true, template, FixedAccount.GuaranteeCounterpart, beneficiary, rial, text, fx, cur));
                lines.Add(Fixed(false, template, i.Kind.IsNote() ? FixedAccount.GuaranteeNotesByCompany : FixedAccount.GuaranteeChequesByCompany, beneficiary, rial, text, fx, cur));
                continue;
            }

            lines.Add(new VoucherLine(true, purposeGroupAccount, beneficiary, rial, text, null, fx, cur));
            if (IsPayable(i))
            {
                lines.Add(Fixed(false, template, FixedAccount.NotesPayable, beneficiary, rial, text, fx, cur));
            }
            else
            {
                var bank = i.BankAccountId is { } id && banks is not null && banks.TryGetValue(id, out var b) ? b : null;
                lines.Add(new VoucherLine(false, bank?.AccountCode, bank?.DetailCode, rial, text, null, fx, cur));
            }
        }

        return new Voucher(Operation(payment), payment.Date, lines);
    }

    /// <summary>
    /// A sheet with collective payments or adjustments (answers to QE7 and QE8): the credits are the payment's own (cash desk, bank or
    /// «اسناد پرداختنی» for each cheque or note); the debits are the collective rows — each to its purpose group with its main beneficiary —
    /// or one debit of the request's purpose group with its beneficiary, and the adjustments on their own side.
    /// </summary>
    private static Voucher WithExtras(Payment payment, IReadOnlyList<Instrument> instruments, LedgerSide? cashDesk, IReadOnlyDictionary<Guid, LedgerSide>? banks,
        string? purposeGroupAccount, VoucherTemplate template, string title)
    {
        var beneficiary = payment.Beneficiary.DetailCode;
        var lines = new List<VoucherLine>();
        if (payment.Extras.CollectiveList.Count > 0)
        {
            lines.AddRange(payment.Extras.CollectiveList.Select(c => new VoucherLine(true, c.LedgerAccountCode, c.DetailCode, c.Amount,
                $"{c.Purpose} – {c.Name} (پرداخت جمعی از طریق {payment.Beneficiary.DisplayName}) – درخواست وجه {payment.RequestNumber}")));
        }
        else
        {
            lines.Add(new VoucherLine(true, purposeGroupAccount, beneficiary, payment.MainDebitRial, title));
        }

        lines.AddRange(payment.Extras.AdjustmentList.Select(a => new VoucherLine(a.IsDebit, a.AccountCode, a.DetailCode, a.Amount, $"{a.Description} – {title}")));
        if (payment.Kind == PaymentKind.Cash)
        {
            lines.Add(new VoucherLine(false, cashDesk?.AccountCode, cashDesk?.DetailCode, payment.TotalRial, title));
        }
        else if (payment.BankAccountId is { } paidFrom && instruments.Count == 0)
        {
            var bank = banks is not null && banks.TryGetValue(paidFrom, out var b) ? b : null;
            lines.Add(new VoucherLine(false, bank?.AccountCode, bank?.DetailCode, payment.TotalRial, title));
        }

        foreach (var i in instruments)
        {
            var text = $"{Name(i)} – {title}";
            if (IsPayable(i))
            {
                lines.Add(Fixed(false, template, FixedAccount.NotesPayable, beneficiary, i.Amount.ToRial(), text, null, null));
            }
            else
            {
                var bank = i.BankAccountId is { } id && banks is not null && banks.TryGetValue(id, out var b) ? b : null;
                lines.Add(new VoucherLine(false, bank?.AccountCode, bank?.DetailCode, i.Amount.ToRial(), text));
            }
        }

        return new Voucher(Operation(payment), payment.Date, lines);
    }

    /// <summary>
    /// Booked to «اسناد پرداختنی» rather than the bank: an ordinary note, and a cheque due after the day it is written («چک مدت دار»). A
    /// current cheque («چک روز / نقدی») is due on its issue date.
    /// </summary>
    public static bool IsPayable(Instrument i) =>
        !i.Kind.IsGuarantee() && (i.Kind.IsNote() || (i.DueDate is { } due && due > i.IssueDate));

    /// <summary>
    /// The backup account tops the current account up when a current cheque is delivered (owner's answer to QE4; owner's table «پرداخت چک
    /// نقدی - حساب پشتیبان»: (1) Dr the receiving bank / Cr the backup bank, each with its own تفصیل).
    /// </summary>
    public static Voucher ForBackupDraw(Instrument cheque, FiscalDate date, LedgerSide account, LedgerSide backup)
    {
        ArgumentNullException.ThrowIfNull(cheque);
        var text = $"انتقال از حساب پشتیبان بابت چک {cheque.Number} – {cheque.Counterparty.DisplayName}";
        return new Voucher($"انتقال از حساب پشتیبان – چک {cheque.Number}", date,
        [
            new VoucherLine(true, account.AccountCode, account.DetailCode, cheque.Amount.ToRial(), text),
            new VoucherLine(false, backup.AccountCode, backup.DetailCode, cheque.Amount.ToRial(), text),
        ]);
    }

    /// <summary>
    /// «ابطال چک صادره» (owner's answer to QE12; manual «ابطال و تعویض»: "آیا سند حسابداری مربوط به چک ابطال شده صادر شود؟"; owner's table
    /// «عودت چک پرداختنی صادره نزد ذینفع و ابطال آن»: Dr اسناد پرداختنی / Cr بستانکاران): the reverse of the cheque's pair on its payment
    /// sheet — Dr the bank (current cheque), «اسناد پرداختنی» (post-dated) or «چک انتظامی به عهده شرکت» (guarantee) / Cr the purpose group (or
    /// «طرف حساب انتظامی»), with the beneficiary.
    /// </summary>
    public static Voucher ForCancelledIssue(Instrument cheque, FiscalDate date, LedgerSide bank, string? purposeGroupAccount, VoucherTemplate template)
    {
        ArgumentNullException.ThrowIfNull(cheque);
        ArgumentNullException.ThrowIfNull(template);
        var beneficiary = cheque.Counterparty.DetailCode;
        var rial = cheque.Amount.ToRial();
        decimal? fx = cheque.Amount.IsRial ? null : cheque.Amount.Amount;
        var cur = fx is null ? null : cheque.Amount.Currency;
        var text = $"ابطال {Name(cheque)} – {cheque.Counterparty.DisplayName}";
        var lines = new List<VoucherLine>();
        if (cheque.Kind.IsGuarantee())
        {
            lines.Add(Fixed(true, template, cheque.Kind.IsNote() ? FixedAccount.GuaranteeNotesByCompany : FixedAccount.GuaranteeChequesByCompany, beneficiary, rial, text, fx, cur));
            lines.Add(Fixed(false, template, FixedAccount.GuaranteeCounterpart, beneficiary, rial, text, fx, cur));
        }
        else
        {
            lines.Add(IsPayable(cheque) ? Fixed(true, template, FixedAccount.NotesPayable, beneficiary, rial, text, fx, cur)
                : new VoucherLine(true, bank.AccountCode, bank.DetailCode, rial, text, null, fx, cur));
            lines.Add(new VoucherLine(false, purposeGroupAccount, beneficiary, rial, text, null, fx, cur));
        }

        return new Voucher($"ابطال {Name(cheque)}", date, lines);
    }

    /// <summary>The operation's name without the sheet number (the form's preview, before a number is taken).</summary>
    public static string OperationName(PaymentKind kind) => kind switch
    {
        PaymentKind.Cash => "پرداخت نقدی",
        PaymentKind.Notes => "پرداخت سفته",
        PaymentKind.Transfer => "پرداخت انتقال وجه",
        _ => "پرداخت چک",
    };

    /// <summary>«پایا – پیگیری 123456», as the bank statement shows it, so the voucher line is found against it.</summary>
    public static string TransferName(Payment p) => p.Transfer is { } t
        ? (t.Method switch
        {
            TransferMethod.Paya => "پایا",
            TransferMethod.Satna => "ساتنا",
            TransferMethod.Pol => "پل",
            TransferMethod.Internal => "انتقال داخلی",
            TransferMethod.BankToCard => "بانک به کارت",
            TransferMethod.CashDeskToCard => "صندوق به کارت",
            _ => "کارت به کارت",
        }) + $" – پیگیری {t.TrackingNumber}"
        : "انتقال وجه";

    private static string Operation(Payment p) => $"{OperationName(p.Kind)} – برگ پرداخت {p.Number}";

    private static string Name(Instrument i) => i.Kind switch
    {
        InstrumentKind.GuaranteeCheque => $"چک انتظامی {i.Number}",
        InstrumentKind.GuaranteeNote => $"سفته انتظامی {i.Number}",
        InstrumentKind.PromissoryNote => $"سفته {i.Number}" + (i.DueDate is { } d ? $" سررسید {d.ToJalaliString()}" : " عندالمطالبه"),
        _ => $"چک {i.Number}" + (i.DueDate is { } due && due > i.IssueDate ? $" سررسید {due.ToJalaliString()}" : string.Empty),
    };

    private static VoucherLine Fixed(bool debit, VoucherTemplate t, FixedAccount account, string? detail, decimal amount, string text, decimal? foreign, string? currency) =>
        t.CodeOf(account) is { } code
            ? new VoucherLine(debit, code, detail, amount, text, null, foreign, currency)
            : new VoucherLine(debit, null, detail, amount, text, account, foreign, currency);
}

/// <summary>
/// The voucher of a petty cash statement (owner's table «پرداخت تنخواه گردان»: Dr گروه بابت, تفصیل مرکز / Cr تنخواه گردان, تنخواه دار; manual:
/// "جهت هر مورد و رکورد پرداخت یک سطر بدهکار … بستانکار: حساب معین مربوط به پرداخت های تنخواه گردان همراه با شماره حساب تفصیل دارنده
/// تنخواه گردان معادل جمع کل پرداخت های انجام شده"). Lines not approved («واخواهی») are not booked.
/// </summary>
public static class PettyCashVouchers
{
    public const string OperationName = "پرداخت تنخواه گردان";

    public static Voucher ForStatement(Treasury.Cashflow.Domain.PettyCash.PettyCashStatement statement)
    {
        ArgumentNullException.ThrowIfNull(statement);
        var lines = new List<VoucherLine>();
        foreach (var l in statement.Lines.Where(l => l.Approved))
        {
            lines.Add(new VoucherLine(true, l.LedgerAccountCode, l.Detail1Code, l.Amount,
                $"{l.Purpose} – {l.PurposeGroupName} – تنخواه {statement.HolderName} ({l.PaymentDate.ToJalaliString()})"));
        }

        lines.Add(new VoucherLine(false, statement.FundLedgerAccountCode, statement.HolderDetailCode, statement.ApprovedTotal,
            $"صورت پرداخت‌های تنخواه گردان {statement.HolderName} شماره {statement.Number}"));
        return new Voucher($"{OperationName} – صورت {statement.Number}", statement.Date, lines);
    }
}
