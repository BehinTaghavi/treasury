-- «سود و زیان تسعیر نرخ ارز» (FxGainLoss) joins the fixed accounts of the voucher template (owner, 1 Dec 2026, answers to QV4–QV6): a
-- foreign-currency payment of a bank account or cash desk leaves it at its weighted average, and the difference from the day rate is
-- debited to this account (loss) or credited to it (gain), without تفصیل. Numbered 061: 059 and 060 are taken by report no. 3.
-- This is the last script that defines the list of fixed accounts: it checks every row; it matches the enum FixedAccount of the .NET domain.
ALTER TABLE cashflow.voucher_account DROP CONSTRAINT IF EXISTS voucher_account_key_known;
ALTER TABLE cashflow.voucher_account ADD CONSTRAINT voucher_account_key_known CHECK (account_key IN (
    'ChequesInCashDesk', 'ChequesInCollection', 'ProtestedCheques', 'GuaranteeChequesForCompany', 'GuaranteeCounterpart', 'BadDebts',
    'ProtestedChequesInLegal', 'GuaranteeChequesInLegal', 'GuaranteeNotesForCompany', 'NotesInCollection', 'FundsInTransit', 'BankFees',
    'NotesPayable', 'GuaranteeChequesByCompany', 'GuaranteeNotesByCompany', 'FxGainLoss'));
