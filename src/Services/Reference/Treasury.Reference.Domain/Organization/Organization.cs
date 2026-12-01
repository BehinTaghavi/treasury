using System.Numerics;
using System.Text.RegularExpressions;
using Treasury.BuildingBlocks.Domain;
using Treasury.Reference.Domain.Catalogue;
using Treasury.Reference.Domain.Ledger;

namespace Treasury.Reference.Domain.Organization;

/// <summary>What the copy of the accounting system's تفصیل list says about one code; null in place of a fact: no such تفصیل.</summary>
/// <param name="IsCostCenter">Marked as a cost centre or of a cost-centre type (owner, 13 Nov 2026).</param>
/// <param name="Role">Staff, cost centre or organisational unit, from the type; null for other تفصیل.</param>
public sealed record DetailFact(string Code, string Name, bool IsCostCenter, bool IsActive, DetailRole? Role = null);

internal static class Rules
{
    public static void Require(bool condition, string code, string message)
    {
        if (!condition)
        {
            throw new DomainException(code, message);
        }
    }

    public static string Name(string? text, int max, string required, string tooLong)
    {
        var cleaned = PersianText.Clean(text);
        Require(cleaned.Length > 0, required, "A name is required.");
        Require(cleaned.Length <= max, tooLong, $"At most {max} characters.");
        return cleaned;
    }

    public static string? Optional(string? text) => PersianText.Clean(text) is { Length: > 0 } c ? c : null;

    /// <summary>A تفصیل that exists; a newly chosen one must be active, one kept from before may have been switched off since.</summary>
    public static DetailFact Detail(string code, DetailFact? fact, string? kept, string notFound, string inactive)
    {
        Require(fact is not null, notFound, $"تفصیل {code} is not in the list.");
        Require(fact!.IsActive || code == kept, inactive, $"تفصیل {code} is inactive.");
        return fact;
    }
}

/// <summary>
/// A department (واحد سازمانی; the manual says «بخش») of the company that requests money, new-version manual item 12: a number, a title and the
/// cost centres (مراکز هزینه, تفصیل marked as cost centres in the accounting system) it consists of.
/// </summary>
public sealed class Department : AggregateRoot<Guid>
{
    public const int MaxNameLength = 100;

    private Department(Guid id, int number, string name, IReadOnlyList<string> costCenters)
        : base(id)
    {
        Number = number;
        Name = name;
        CostCenterCodes = costCenters;
        IsActive = true;
    }

    /// <summary>Manual: "جهت هر بخش یک شماره شناسائی اختصاص داده میشود" – typed by the user, unique.</summary>
    public int Number { get; private set; }

    public string Name { get; private set; }

    public string NameKey => PersianText.Key(Name);

    /// <summary>Codes of the cost-centre تفصیل of the department (manual: "هر بخش ... میتواند از چند مرکز هزینه تشکیل شده باشد").</summary>
    public IReadOnlyList<string> CostCenterCodes { get; private set; }

    public bool IsActive { get; private set; }

    /// <param name="facts">The تفصیل named on the form as found in the list, by code.</param>
    public static Department Register(Guid id, int number, string name, IEnumerable<string> costCenters, IReadOnlyDictionary<string, DetailFact> facts)
    {
        var d = new Department(id, ValidNumber(number), Rules.Name(name, MaxNameLength, "Department.NameRequired", "Department.NameTooLong"), ValidCenters(costCenters, facts, []));
        d.Raise(DepartmentChanged.From(d));
        return d;
    }

    public void Edit(int number, string name, IEnumerable<string> costCenters, IReadOnlyDictionary<string, DetailFact> facts)
    {
        var n = ValidNumber(number);
        var title = Rules.Name(name, MaxNameLength, "Department.NameRequired", "Department.NameTooLong");
        var centers = ValidCenters(costCenters, facts, CostCenterCodes);
        if (n == Number && title == Name && centers.SequenceEqual(CostCenterCodes))
        {
            return;
        }

        (Number, Name, CostCenterCodes) = (n, title, centers);
        Raise(DepartmentChanged.From(this));
    }

    public void Activate() => SetActive(true);

    public void Deactivate() => SetActive(false);

    /// <summary>Only a department without requesters is deleted (owner, 11 Nov 2026: delete only what nothing refers to).</summary>
    public void Delete(bool hasRequesters)
    {
        Rules.Require(!hasRequesters, "Department.HasRequesters", "Requesters belong to this department; move or delete them first.");
        Raise(new DepartmentDeleted(Id));
    }

    public static Department Restore(Guid id, int number, string name, IReadOnlyList<string> costCenters, bool isActive, long version)
    {
        var d = new Department(id, number, name, costCenters) { IsActive = isActive };
        d.SetLoadedVersion(version);
        return d;
    }

    private void SetActive(bool active)
    {
        if (IsActive != active)
        {
            IsActive = active;
            Raise(DepartmentChanged.From(this));
        }
    }

    private static int ValidNumber(int number)
    {
        Rules.Require(number > 0, "Department.NumberInvalid", "The department number is a positive number.");
        return number;
    }

    private static List<string> ValidCenters(IEnumerable<string> codes, IReadOnlyDictionary<string, DetailFact> facts, IReadOnlyList<string> kept)
    {
        ArgumentNullException.ThrowIfNull(codes);
        var list = codes.Select(Rules.Optional).OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
        foreach (var code in list)
        {
            var fact = Rules.Detail(code, facts.GetValueOrDefault(code), kept.Contains(code) ? code : null, "Department.CostCenterNotFound", "Department.CostCenterInactive");
            Rules.Require(fact.IsCostCenter, "Department.NotCostCenter", $"تفصیل {code} is not a cost centre.");
        }

        return list;
    }
}

public sealed record DepartmentChanged(Guid DepartmentId, int Number, string Name, IReadOnlyList<string> CostCenterCodes, bool IsActive) : DomainEvent
{
    public static DepartmentChanged From(Department d) => new(d.Id, d.Number, d.Name, d.CostCenterCodes, d.IsActive);
}

public sealed record DepartmentDeleted(Guid DepartmentId) : DomainEvent;

/// <summary>
/// A person who requests money (درخواست کننده وجوه), new-version manual item 13: a number, the person's تفصیل (the name comes from it;
/// of any type: owner, 30 Nov 2026 — companies name their types of تفصیل in their own way, so the user chooses the type; until then a
/// staff تفصیل, report no. 2, item 6), department and cost centre. Since 30 Nov 2026 the form shows the تفصیل instead of the number, which is given automatically. The department is optional
/// (owner, 13 Nov 2026: Iran Nazho Co. has no departments); when given and it lists its cost centres, the cost centre is one of them.
/// </summary>
public sealed class Requester : AggregateRoot<Guid>
{
    public const int MaxNameLength = 100;

    private Requester(Guid id, int number, string fullName, Guid? departmentId, string costCenterCode, string? personDetailCode)
        : base(id)
    {
        PersonDetailCode = personDetailCode;
        Number = number;
        FullName = fullName;
        DepartmentId = departmentId;
        CostCenterCode = costCenterCode;
        IsActive = true;
    }

    public int Number { get; private set; }

    public string FullName { get; private set; }

    public Guid? DepartmentId { get; private set; }

    /// <summary>The staff تفصیل of the requester; empty only on requesters saved before report no. 2.</summary>
    public string? PersonDetailCode { get; private set; }

    public string CostCenterCode { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>A payment request names this requester (recorded by requests-svc); then it is never deleted.</summary>
    public bool IsInUse { get; private set; }

    /// <param name="personCode">The requester's staff تفصیل; <paramref name="person"/> is what the list says about it.</param>
    public static Requester Register(
        Guid id, int number, Department? department, string costCenterCode, DetailFact? costCenter, string personCode, DetailFact? person)
    {
        var (n, name, dep, cc, p) = Validate(number, department, costCenterCode, costCenter, personCode, person, null);
        var r = new Requester(id, n, name, dep, cc, p);
        r.Raise(RequesterChanged.From(r));
        return r;
    }

    public void Edit(int number, Department? department, string costCenterCode, DetailFact? costCenter, string personCode, DetailFact? person)
    {
        var v = Validate(number, department, costCenterCode, costCenter, personCode, person, this);
        if (v == (Number, FullName, DepartmentId, CostCenterCode, PersonDetailCode))
        {
            return;
        }

        (Number, FullName, DepartmentId, CostCenterCode, PersonDetailCode) = v;
        Raise(RequesterChanged.From(this));
    }

    public void Activate() => SetActive(true);

    public void Deactivate() => SetActive(false);

    public bool MarkInUse()
    {
        if (IsInUse)
        {
            return false;
        }

        IsInUse = true;
        return true;
    }

    public void Delete()
    {
        Rules.Require(!IsInUse, "Requester.InUse", "Payment requests name this requester; switch them off instead.");
        Raise(new RequesterDeleted(Id));
    }

    /// <summary>
    /// Owner's report no. 3 on the cloud treasury (30 Nov 2026), item 12: a requester is not defined twice — another requester with the
    /// same تفصیل is refused (requesters saved before 30 Nov 2026 without a تفصیل are not compared).
    /// </summary>
    public void CheckNotDuplicateOf(IEnumerable<Requester> others)
    {
        ArgumentNullException.ThrowIfNull(others);
        if (PersonDetailCode is { } code && others.FirstOrDefault(o => o.Id != Id && o.PersonDetailCode == code) is { } other)
        {
            throw new DomainException("Requester.PersonTaken", $"تفصیل {code} is already requester number {other.Number}.");
        }
    }

    public static Requester Restore(
        Guid id, int number, string fullName, Guid? departmentId, string costCenterCode, bool isActive, bool isInUse, long version, string? personDetailCode = null)
    {
        var r = new Requester(id, number, fullName, departmentId, costCenterCode, personDetailCode) { IsActive = isActive, IsInUse = isInUse };
        r.SetLoadedVersion(version);
        return r;
    }

    private static (int, string, Guid?, string, string?) Validate(
        int number, Department? department, string costCenterCode, DetailFact? fact, string personCode, DetailFact? person, Requester? before)
    {
        Rules.Require(number > 0, "Requester.NumberInvalid", "The requester number is a positive number.");
        var pc = Rules.Optional(personCode) ?? throw new DomainException("Requester.PersonRequired", "Choose the requester's تفصیل.");
        var p = Rules.Detail(pc, person, before?.PersonDetailCode, "Requester.PersonNotFound", "Requester.PersonInactive");
        var name = Rules.Name(p.Name, MaxNameLength, "Requester.NameRequired", "Requester.NameTooLong");
        Rules.Require(department is null || department.IsActive || department.Id == before?.DepartmentId, "Requester.DepartmentInactive", "The department is switched off.");
        var code = Rules.Optional(costCenterCode) ?? throw new DomainException("Requester.CostCenterRequired", "The cost centre of the requester is required.");
        var cc = Rules.Detail(code, fact, before?.CostCenterCode, "Requester.CostCenterNotFound", "Requester.CostCenterInactive");
        Rules.Require(cc.IsCostCenter, "Requester.NotCostCenter", $"تفصیل {code} is not a cost centre.");
        Rules.Require(department is null || department.CostCenterCodes.Count == 0 || department.CostCenterCodes.Contains(code), "Requester.CostCenterNotInDepartment",
            $"Cost centre {code} is not one of the department's cost centres.");
        return (number, name, department?.Id, code, pc);
    }

    private void SetActive(bool active)
    {
        if (IsActive != active)
        {
            IsActive = active;
            Raise(RequesterChanged.From(this));
        }
    }
}

public sealed record RequesterChanged(Guid RequesterId, int Number, string FullName, Guid? DepartmentId, string CostCenterCode, bool IsActive) : DomainEvent
{
    public static RequesterChanged From(Requester r) => new(r.Id, r.Number, r.FullName, r.DepartmentId, r.CostCenterCode, r.IsActive);
}

public sealed record RequesterDeleted(Guid RequesterId) : DomainEvent;

/// <summary>The bank details of a beneficiary as typed on the form.</summary>
/// <param name="CardNumber">The beneficiary's bank card (16 digits with the Luhn check digit), paid card to card, bank to card or cash desk
/// to card (owner's report no. 3 on the cloud treasury, 30 Nov 2026, item 6: «ذینفع میتواند بجای حساب بانکی کارت بانک داشته باشد»).</param>
public sealed record BeneficiaryBank(Guid? BankId, string? BranchName, string? AccountNumber, string? Sheba, string? CardNumber = null);

/// <summary>Real person (شخص حقیقی) or legal person (شخص حقوقی, a company or organisation).</summary>
public enum BeneficiaryKind
{
    Natural,
    Legal,
}

/// <summary>
/// Who the beneficiary is (owner's report no. 2, item 7): a real person's national code (کد ملی, 10 digits) or a legal person's
/// national ID (شناسه ملی, 11 digits) – required, checked with their check digit – and the postal address and 10-digit postal code.
/// </summary>
public sealed record BeneficiaryIdentity(BeneficiaryKind Kind, string? NationalId, string? PostalAddress, string? PostalCode);

/// <summary>
/// The groups an entry of «ذینفعان / متعهدین / ضامنین» belongs to (owner, 19 Nov 2026: one form for the three groups, told apart at the
/// top of the form; each list box takes its own group): a beneficiary is paid (payment requests), an obligor (متعهد) and a guarantor
/// (ضامن) are named on promissory notes. One person may be in more than one group.
/// </summary>
[Flags]
public enum PartyRoles
{
    None = 0,
    Beneficiary = 1,
    Obligor = 2,
    Guarantor = 4,
}

/// <summary>
/// How to reach the person (owner, 19 Nov 2026): the landline with its area code (پیش شماره, at most 4 digits, typed in a box of its
/// own) and the mobile number.
/// </summary>
public sealed record BeneficiaryContact(string? AreaCode, string? Phone, string? Mobile);

/// <summary>
/// A beneficiary (ذینفع), new-version manual item 14: the تفصیل (the beneficiary must exist in the accounting system first), the
/// registered legal title printed on cheques (by default the تفصیل title), bank, branch, account number, Sheba (شبا: needed when the
/// paying bank differs from the beneficiary's) and a phone number. MVC: Beneficiaries, BeneficiariesDetailInfo, Beneficiaries_TELS.
/// Owner, 19 Nov 2026: the same entry also serves obligors and guarantors (<see cref="PartyRoles"/>) and carries a mobile number. Its
/// تفصیل may be of any type (owner, 30 Nov 2026: companies name their types of تفصیل in their own way, so the user chooses the type on
/// the form; from 19 to 30 Nov 2026 only staff, customers, persons and companies, and suppliers were accepted).
/// </summary>
public sealed partial class Beneficiary : AggregateRoot<Guid>
{
    public const int MaxNameLength = 150;

    public const int MaxAddressLength = 300;

    private Beneficiary(Guid id, string detailCode, string legalName, BeneficiaryBank bank, string? phone, BeneficiaryIdentity? identity, PartyRoles roles,
        string? mobile, string? areaCode)
        : base(id)
    {
        (Roles, Mobile, PhoneAreaCode) = (roles, mobile, areaCode);
        Identity = identity;
        DetailCode = detailCode;
        LegalName = legalName;
        Bank = bank;
        Phone = phone;
        IsActive = true;
    }

    public string DetailCode { get; private set; }

    /// <summary>Manual: "عنوان حقوقی ثبت شده" – printed on the cheque; defaults to the تفصیل title.</summary>
    public string LegalName { get; private set; }

    public BeneficiaryBank Bank { get; private set; }

    public string? Phone { get; private set; }

    /// <summary>Area code of <see cref="Phone"/> (پیش شماره, e.g. 021); empty on entries saved before 19 Nov 2026, whose phone may hold it.</summary>
    public string? PhoneAreaCode { get; private set; }

    /// <summary>Mobile number, kept as 09 and nine digits.</summary>
    public string? Mobile { get; private set; }

    /// <summary>Beneficiary, obligor and/or guarantor; entries saved before 19 Nov 2026 are beneficiaries.</summary>
    public PartyRoles Roles { get; private set; }

    public bool Is(PartyRoles role) => (Roles & role) == role;

    /// <summary>National code or ID, address and postal code; empty only on beneficiaries saved before report no. 2.</summary>
    public BeneficiaryIdentity? Identity { get; private set; }

    public bool IsActive { get; private set; }

    /// <summary>A payment request or issued cheque names this beneficiary; then it is never deleted.</summary>
    public bool IsInUse { get; private set; }

    /// <param name="bank">The beneficiary's bank as loaded by the use case (a bank-name entry); null when none was chosen.</param>
    /// <param name="roles">The groups of the entry; at least one (owner, 19 Nov 2026).</param>
    /// <param name="contact">Area code and mobile number; <paramref name="phone"/> is the landline number.</param>
    public static Beneficiary Register(
        Guid id, string detailCode, DetailFact? detail, string? legalName, BeneficiaryBank form, CatalogueItem? bank, string? phone, BeneficiaryIdentity? identity,
        PartyRoles roles = PartyRoles.Beneficiary, BeneficiaryContact? contact = null)
    {
        var v = Validate(detailCode, detail, legalName, form, bank, phone, null);
        var c = CheckContact(v.Phone, contact);
        var groups = CheckRoles(roles);
        var checkedIdentity = CheckIdentity(identity);
        var b = new Beneficiary(id, v.Code, v.Name, v.Bank, v.Phone, checkedIdentity, groups, c.Mobile, c.AreaCode);
        b.Raise(BeneficiaryChanged.From(b));
        return b;
    }

    public void Edit(string detailCode, DetailFact? detail, string? legalName, BeneficiaryBank form, CatalogueItem? bank, string? phone, BeneficiaryIdentity? identity,
        PartyRoles? roles = null, BeneficiaryContact? contact = null)
    {
        var v = Validate(detailCode, detail, legalName, form, bank, phone, this);
        var id = CheckIdentity(identity);
        var groups = CheckRoles(roles ?? Roles);
        // A payment request names it as its beneficiary: it stays one (it may gain the other groups).
        Rules.Require(!IsInUse || !Is(PartyRoles.Beneficiary) || (groups & PartyRoles.Beneficiary) != 0, "Beneficiary.RoleInUse",
            "Payment requests name this entry as their beneficiary; it stays a beneficiary.");
        var c = contact is null ? (AreaCode: v.Phone is null ? null : PhoneAreaCode, Mobile) : CheckContact(v.Phone, contact);
        if (v == (DetailCode, LegalName, Bank, Phone) && id == Identity && groups == Roles && c == (PhoneAreaCode, Mobile))
        {
            return;
        }

        (DetailCode, LegalName, Bank, Phone) = v;
        (Identity, Roles, PhoneAreaCode, Mobile) = (id, groups, c.AreaCode, c.Mobile);
        Raise(BeneficiaryChanged.From(this));
    }

    public void Activate() => SetActive(true);

    public void Deactivate() => SetActive(false);

    public bool MarkInUse()
    {
        if (IsInUse)
        {
            return false;
        }

        IsInUse = true;
        return true;
    }

    public void Delete()
    {
        Rules.Require(!IsInUse, "Beneficiary.InUse", "Payments name this beneficiary; switch them off instead.");
        Raise(new BeneficiaryDeleted(Id));
    }

    public static Beneficiary Restore(
        Guid id, string detailCode, string legalName, BeneficiaryBank bank, string? phone, bool isActive, bool isInUse, long version, BeneficiaryIdentity? identity = null,
        PartyRoles roles = PartyRoles.Beneficiary, string? mobile = null, string? areaCode = null)
    {
        var b = new Beneficiary(id, detailCode, legalName, bank, phone, identity, roles, mobile, areaCode) { IsActive = isActive, IsInUse = isInUse };
        b.SetLoadedVersion(version);
        return b;
    }

    /// <summary>
    /// Iranian IBAN (شبا): "IR" and 24 digits, checked with the ISO 13616 mod-97 rule. Spaces, dashes and Persian digits are
    /// accepted and the "IR" may be left out. Returns the normalised form or null when the text is not a valid Sheba.
    /// </summary>
    public static string? NormaliseSheba(string? text) => ShebaShape(text) is { } sheba && ShebaCheckDigitsFit(sheba) ? sheba : null;

    /// <summary>"IR" and 24 digits, whatever the check digits; null when the text has another shape.</summary>
    private static string? ShebaShape(string? text)
    {
        var digits = PersianText.Key(text).ToUpperInvariant().Replace("-", string.Empty, StringComparison.Ordinal);
        if (ShebaDigits().IsMatch(digits))
        {
            digits = "IR" + digits;
        }

        return ShebaPattern().IsMatch(digits) ? digits : null;
    }

    /// <summary>Move "IR" and the check digits to the end, letters as numbers (I=18, R=27): the remainder mod 97 must be 1.</summary>
    private static bool ShebaCheckDigitsFit(string sheba) =>
        BigInteger.Parse(sheba[4..] + "1827" + sheba[2..4], System.Globalization.CultureInfo.InvariantCulture) % 97 == 1;

    /// <summary>
    /// Iranian national code (کد ملی): 10 digits; the last is a check digit. s = Σ digit(i)·(10−i) for the first nine; with
    /// r = s mod 11 the check digit is r when r &lt; 2, otherwise 11 − r. Ten equal digits are refused.
    /// </summary>
    public static bool IsNationalCode(string digits)
    {
        if (digits.Length != 10 || !digits.All(char.IsAsciiDigit) || digits.Distinct().Count() == 1)
        {
            return false;
        }

        var s = 0;
        for (var i = 0; i < 9; i++)
        {
            s += (digits[i] - '0') * (10 - i);
        }

        var r = s % 11;
        return digits[9] - '0' == (r < 2 ? r : 11 - r);
    }

    /// <summary>
    /// National ID of a legal person (شناسه ملی): 11 digits; the last is a check digit. With d = 10th digit + 2 and weights
    /// 29, 27, 23, 19, 17 (twice), s = Σ (digit(i) + d)·weight(i) for the first ten; the check digit is s mod 11 (10 counts as 0).
    /// </summary>
    public static bool IsLegalNationalId(string digits)
    {
        if (digits.Length != 11 || !digits.All(char.IsAsciiDigit) || digits.Distinct().Count() == 1)
        {
            return false;
        }

        int[] weights = [29, 27, 23, 19, 17, 29, 27, 23, 19, 17];
        var d = digits[9] - '0' + 2;
        var s = 0;
        for (var i = 0; i < 10; i++)
        {
            s += (digits[i] - '0' + d) * weights[i];
        }

        var r = s % 11;
        return digits[10] - '0' == (r == 10 ? 0 : r);
    }

    private static BeneficiaryIdentity CheckIdentity(BeneficiaryIdentity? identity)
    {
        var kind = identity?.Kind ?? BeneficiaryKind.Natural;
        var id = PersianText.Key(identity?.NationalId).Replace("-", string.Empty, StringComparison.Ordinal);
        if (kind == BeneficiaryKind.Natural)
        {
            Rules.Require(id.Length > 0, "Beneficiary.NationalCodeRequired", "The national code (کد ملی) of a real person is required.");
            Rules.Require(IsNationalCode(id), "Beneficiary.NationalCodeInvalid", "The national code has 10 digits and a valid check digit.");
        }
        else
        {
            Rules.Require(id.Length > 0, "Beneficiary.LegalIdRequired", "The national ID (شناسه ملی) of a legal person is required.");
            Rules.Require(IsLegalNationalId(id), "Beneficiary.LegalIdInvalid", "The national ID has 11 digits and a valid check digit.");
        }

        var address = Rules.Optional(identity?.PostalAddress);
        Rules.Require(address is null || address.Length <= MaxAddressLength, "Beneficiary.AddressTooLong", $"An address has at most {MaxAddressLength} characters.");
        var postal = Rules.Optional(identity?.PostalCode) is { } p ? PersianText.Key(p).Replace("-", string.Empty, StringComparison.Ordinal) : null;
        Rules.Require(postal is null || (postal.Length == 10 && postal.All(char.IsAsciiDigit)), "Beneficiary.PostalCodeInvalid", "A postal code has 10 digits.");
        return new BeneficiaryIdentity(kind, id, address, postal);
    }

    /// <summary>Bank card: 16 digits with the Luhn check digit (as the company's cards in accounts-svc).</summary>
    public static bool IsCardNumber(string digits)
    {
        if (digits.Length != 16 || !digits.All(char.IsAsciiDigit))
        {
            return false;
        }

        var sum = 0;
        for (var i = 0; i < 16; i++)
        {
            var d = digits[15 - i] - '0';
            if (i % 2 == 1)
            {
                d = d * 2 > 9 ? (d * 2) - 9 : d * 2;
            }

            sum += d;
        }

        return sum % 10 == 0;
    }

    /// <summary>
    /// Owner's report no. 3 on the cloud treasury (30 Nov 2026), items 8 and 12: «کد های ملی، شناسه ملی، شماره حساب بانکی، شماره شبا، کد
    /// پستی تکراری نباید ... وجود داشته باشد» and «امکان تعریف ذینفعان / متعهدین / ضامنین ... بصورت تکراری نباید فراهم باشد». One person is
    /// one entry: another entry with the same national code or ID, the same account number at the same bank, the same Sheba, the same card
    /// or the same postal code is refused (the تفصیل itself is checked by the use case, Beneficiary.DetailTaken). An account number is
    /// compared within its bank: two banks may give the same number to different people. Entries saved before this rule are not changed;
    /// the rule applies when one of them is saved again.
    /// </summary>
    public void CheckNotDuplicateOf(IEnumerable<Beneficiary> others)
    {
        ArgumentNullException.ThrowIfNull(others);
        foreach (var other in others.Where(o => o.Id != Id))
        {
            Rules.Require(!Same(Identity?.NationalId, other.Identity?.NationalId), "Beneficiary.NationalIdTaken",
                $"'{other.LegalName}' already has this national code or ID.");
            Rules.Require(!(Bank.BankId == other.Bank.BankId && Same(AccountKey(Bank.AccountNumber), AccountKey(other.Bank.AccountNumber))), "Beneficiary.AccountNumberTaken",
                $"'{other.LegalName}' already has this account number at this bank.");
            Rules.Require(!Same(Bank.Sheba, other.Bank.Sheba), "Beneficiary.ShebaTaken", $"'{other.LegalName}' already has this Sheba number.");
            Rules.Require(!Same(Bank.CardNumber, other.Bank.CardNumber), "Beneficiary.CardNumberTaken", $"'{other.LegalName}' already has this card number.");
            Rules.Require(!Same(Identity?.PostalCode, other.Identity?.PostalCode), "Beneficiary.PostalCodeTaken", $"'{other.LegalName}' already has this postal code.");
        }

        static bool Same(string? a, string? b) => !string.IsNullOrEmpty(a) && string.Equals(a, b, StringComparison.Ordinal);

        static string? AccountKey(string? account) => account is null ? null : new string(PersianText.Key(account).Where(char.IsAsciiDigit).ToArray()).TrimStart('0');
    }

    private static string Digits(string text) => new(PersianText.Key(text).Where(char.IsAsciiDigit).ToArray());

    private static PartyRoles CheckRoles(PartyRoles roles)
    {
        const PartyRoles all = PartyRoles.Beneficiary | PartyRoles.Obligor | PartyRoles.Guarantor;
        Rules.Require(roles != PartyRoles.None && (roles & ~all) == 0, "Beneficiary.RoleRequired", "Tick at least one of: beneficiary, obligor, guarantor.");
        return roles;
    }

    /// <summary>
    /// Owner, 19 Nov 2026: the area code in a box of its own (at most 4 digits, e.g. 021) and the mobile number (09 and nine digits; +98
    /// or 0098 in front and a missing 0 are accepted). An area code without a phone number is dropped.
    /// </summary>
    private static (string? AreaCode, string? Mobile) CheckContact(string? phone, BeneficiaryContact? contact)
    {
        string? Digits(string? text) => Rules.Optional(text) is { } t ? PersianText.Key(t).Replace("-", string.Empty, StringComparison.Ordinal) : null;
        var area = Digits(contact?.AreaCode);
        Rules.Require(area is null || AreaCodePattern().IsMatch(area), "Beneficiary.AreaCodeInvalid", "An area code starts with 0 and has at most 4 digits (e.g. 021).");
        var mobile = Digits(contact?.Mobile);
        if (mobile is not null)
        {
            mobile = mobile.TrimStart('+');
            mobile = mobile.StartsWith("0098", StringComparison.Ordinal) ? "0" + mobile[4..]
                : mobile.StartsWith("98", StringComparison.Ordinal) && mobile.Length == 12 ? "0" + mobile[2..]
                : mobile.Length == 10 && mobile[0] == '9' ? "0" + mobile
                : mobile;
            Rules.Require(MobilePattern().IsMatch(mobile), "Beneficiary.MobileInvalid", "A mobile number is 09 and nine more digits.");
        }

        return (phone is null ? null : area, mobile);
    }

    private static (string Code, string Name, BeneficiaryBank Bank, string? Phone) Validate(
        string detailCode, DetailFact? detail, string? legalName, BeneficiaryBank form, CatalogueItem? bank, string? phone, Beneficiary? before)
    {
        ArgumentNullException.ThrowIfNull(form);
        var code = Rules.Optional(detailCode) ?? throw new DomainException("Beneficiary.DetailRequired", "The تفصیل of the beneficiary is required.");
        var fact = Rules.Detail(code, detail, before?.DetailCode, "Beneficiary.DetailNotFound", "Beneficiary.DetailInactive");
        var name = Rules.Name(Rules.Optional(legalName) ?? fact.Name, MaxNameLength, "Beneficiary.NameRequired", "Beneficiary.NameTooLong");

        var account = Rules.Optional(form.AccountNumber);
        Rules.Require(account is null || AccountPattern().IsMatch(PersianText.Key(account)), "Beneficiary.AccountNumberInvalid", "An account number has digits, dashes and slashes only.");
        string? sheba = null;
        if (Rules.Optional(form.Sheba) is { } typed)
        {
            // Two different mistakes, two messages (owner, 19 Nov 2026: a made-up number of the right length was refused with a text
            // that asked for "IR and 24 digits").
            sheba = ShebaShape(typed) ?? throw new DomainException("Beneficiary.ShebaInvalid", "A Sheba number is IR and 24 digits.");
            Rules.Require(ShebaCheckDigitsFit(sheba), "Beneficiary.ShebaCheckDigits", "The check digits of the Sheba number do not fit: a digit is wrong.");
        }

        if (form.BankId is { } bankId && bankId != Guid.Empty)
        {
            Rules.Require(bank is not null && bank.Kind == CatalogueKind.Bank, "Beneficiary.BankNotFound", "The bank is not in the bank list.");
            Rules.Require(bank!.IsActive || bankId == before?.Bank.BankId, "Beneficiary.BankInactive", "The bank is switched off in the bank list.");
        }

        var bankIdOrNull = form.BankId is { } b && b != Guid.Empty ? b : (Guid?)null;
        Rules.Require(account is null || bankIdOrNull is not null, "Beneficiary.BankRequired", "Choose the beneficiary's bank.");
        var card = Rules.Optional(form.CardNumber) is { } typedCard ? Digits(typedCard) : null;
        Rules.Require(card is null || IsCardNumber(card), "Beneficiary.CardNumberInvalid", "A bank card number has 16 digits and a valid check digit.");

        var phoneText = Rules.Optional(phone);
        Rules.Require(phoneText is null || PhonePattern().IsMatch(PersianText.Key(phoneText)), "Beneficiary.PhoneInvalid", "A phone number has 6 to 15 digits.");
        return (code, name, new BeneficiaryBank(bankIdOrNull, Rules.Optional(form.BranchName), account, sheba, card), phoneText);
    }

    private void SetActive(bool active)
    {
        if (IsActive != active)
        {
            IsActive = active;
            Raise(BeneficiaryChanged.From(this));
        }
    }

    [GeneratedRegex("^[0-9]{24}$")]
    private static partial Regex ShebaDigits();

    [GeneratedRegex("^IR[0-9]{24}$")]
    private static partial Regex ShebaPattern();

    [GeneratedRegex("^[0-9][0-9\\-/.]{0,39}$")]
    private static partial Regex AccountPattern();

    [GeneratedRegex("^\\+?[0-9\\-]{6,20}$")]
    private static partial Regex PhonePattern();

    [GeneratedRegex("^0[0-9]{1,3}$")]
    private static partial Regex AreaCodePattern();

    [GeneratedRegex("^09[0-9]{9}$")]
    private static partial Regex MobilePattern();
}

public sealed record BeneficiaryChanged(
    Guid BeneficiaryId, string DetailCode, string LegalName, Guid? BankId, string? AccountNumber, string? Sheba, bool IsActive,
    PartyRoles Roles = PartyRoles.Beneficiary) : DomainEvent
{
    public static BeneficiaryChanged From(Beneficiary b) => new(b.Id, b.DetailCode, b.LegalName, b.Bank.BankId, b.Bank.AccountNumber, b.Bank.Sheba, b.IsActive, b.Roles);
}

public sealed record BeneficiaryDeleted(Guid BeneficiaryId) : DomainEvent;
