-- Rows the company adds to the treasury voucher template («شابلون اسناد خزانه داری»; owner, 30 Nov 2026: «حساب جدید»، «ویرایش»، «حذف»).
-- Each has its own title (شرح) and an account of the chart. The same account may be on several rows (owner: «حسابی که از قبل گردش
-- دارد را نیز میتوان در شابلون باهمان شماره ثبت نمود»); a title may not be repeated («کنترل شرح تکراری»). The rule that an account with
-- turnover is neither changed nor removed is kept by cashflow-svc (Domain: VoucherTemplate), which reads the confirmed vouchers.
CREATE TABLE IF NOT EXISTS cashflow.voucher_template_row (
    id                   uuid        PRIMARY KEY,
    title                text        NOT NULL CHECK (btrim(title) <> '' AND length(title) <= 150),
    -- PersianText.Key of the title, computed by the application: «اسناد دريافتني» and «اسناد دریافتنی» are the same title.
    title_key            text        NOT NULL CHECK (title_key <> ''),
    ledger_account_code  text        NOT NULL CHECK (btrim(ledger_account_code) <> ''),
    created_at           timestamptz NOT NULL DEFAULT now(),
    updated_at           timestamptz NOT NULL DEFAULT now()
);
CREATE UNIQUE INDEX IF NOT EXISTS voucher_template_row_unique_title ON cashflow.voucher_template_row (title_key);

GRANT SELECT, INSERT, UPDATE, DELETE ON cashflow.voucher_template_row TO cashflow_svc;
GRANT SELECT, INSERT, UPDATE ON cashflow.voucher_template_row TO treasury_migrator;
GRANT SELECT ON cashflow.voucher_template_row TO treasury_readonly;
