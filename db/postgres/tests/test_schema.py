"""Tests of the PostgreSQL schema (partitioning, closed years, cheque sheets, roles).

Run against an empty test database:
    TREASURY_TEST_DSN="host=localhost dbname=treasury_test user=postgres" pytest db/postgres/tests
The database is reset by applying the scripts with apply.sh first.
"""
import os
import subprocess
import threading
import time
import uuid
from datetime import date
from pathlib import Path

import psycopg
import pytest

DSN = os.environ.get("TREASURY_TEST_DSN", "host=localhost dbname=treasury_test user=postgres")
HERE = Path(__file__).resolve().parent.parent


@pytest.fixture(scope="session")
def db():
    params = psycopg.conninfo.conninfo_to_dict(DSN)
    name = params["dbname"]
    admin = psycopg.conninfo.make_conninfo(DSN, dbname="postgres")
    with psycopg.connect(admin, autocommit=True) as c:
        c.execute(f'DROP DATABASE IF EXISTS "{name}" WITH (FORCE)')
        c.execute(f'CREATE DATABASE "{name}"')
    env = dict(os.environ, PGHOST=params.get("host", ""), PGPORT=str(params.get("port", "5432")), PGUSER=params.get("user", "postgres"))
    subprocess.run([str(HERE / "apply.sh"), name], check=True, env=env, capture_output=True)
    with psycopg.connect(DSN, autocommit=True) as c:
        c.execute("SELECT cashflow.open_fiscal_year(1404, '2025-03-21', '2026-03-20')")
        c.execute("SELECT cashflow.open_fiscal_year(1405, '2026-03-21', '2027-03-20')")
    return DSN


def insert_instrument(conn, year, state="InCashDesk", direction="Received"):
    iid = uuid.uuid4()
    conn.execute(
        """INSERT INTO cashflow.instrument (origin_fiscal_year, id, direction, kind, number, bank_name, amount, amount_rial,
               issue_date, due_date, counterparty_id, counterparty_name, purpose, state)
           VALUES (%s, %s, %s, 'OrdinaryCheque', '123', 'ملت', 1000, 1000, %s, %s, %s, 'الف', 'فروش', %s)""",
        (year, iid, direction, date(2025, 4, 1), date(2025, 5, 1), uuid.uuid4(), state))
    return iid


def insert_event(conn, year, instrument_year, iid, seq=1, action="Receive", to_state="InCashDesk"):
    conn.execute(
        """INSERT INTO cashflow.instrument_event (fiscal_year, instrument_year, instrument_id, seq, action, to_state, event_date, user_id)
           VALUES (%s, %s, %s, %s, %s, %s, %s, 'test')""",
        (year, instrument_year, iid, seq, action, to_state, date(2026, 4, 1)))


def test_open_year_creates_partitions(db):
    with psycopg.connect(db) as c:
        names = {r[0] for r in c.execute("SELECT relname FROM pg_class WHERE relname LIKE 'instrument%fy14%'")}
    assert {"instrument_fy1404", "instrument_fy1405", "instrument_event_fy1404", "instrument_event_fy1405"} <= names


def test_rows_go_to_their_year_and_queries_touch_only_that_partition(db):
    with psycopg.connect(db) as c:
        a = insert_instrument(c, 1404)
        insert_instrument(c, 1405)
        assert c.execute("SELECT count(*) FROM cashflow.instrument_fy1404 WHERE id = %s", (a,)).fetchone()[0] == 1
        plan = "\n".join(r[0] for r in c.execute("EXPLAIN SELECT * FROM cashflow.instrument WHERE origin_fiscal_year = 1405 AND state = 'InCashDesk'"))
        assert "instrument_fy1405" in plan and "instrument_fy1404" not in plan


def test_a_year_that_was_never_opened_is_an_error(db):
    with psycopg.connect(db) as c:
        with pytest.raises(psycopg.errors.CheckViolation):
            insert_instrument(c, 1410)


def test_a_step_belongs_to_the_year_it_happens_in(db):
    with psycopg.connect(db) as c:
        iid = insert_instrument(c, 1404)
        insert_event(c, 1404, 1404, iid, 1)
        insert_event(c, 1405, 1404, iid, 2, "RecordCleared", "Cleared")
        rows = c.execute("SELECT fiscal_year FROM cashflow.instrument_event WHERE instrument_id = %s ORDER BY seq", (iid,)).fetchall()
    assert [r[0] for r in rows] == [1404, 1405]


def test_an_event_for_an_unknown_instrument_is_rejected(db):
    with psycopg.connect(db) as c:
        with pytest.raises(psycopg.errors.ForeignKeyViolation):
            insert_event(c, 1405, 1405, uuid.uuid4())


def test_the_same_sheet_can_never_be_used_twice_even_concurrently(db):
    book = uuid.uuid4()
    with psycopg.connect(db, autocommit=True) as c:
        c.execute("INSERT INTO cashflow.cheque_book (id, bank_account_id, first_sheet, last_sheet) VALUES (%s, %s, 1, 25)", (book, uuid.uuid4()))
    errors = []

    def use_sheet(delay):
        try:
            with psycopg.connect(db) as c:
                c.execute("SELECT 1 FROM cashflow.cheque_book WHERE id = %s FOR UPDATE", (book,))
                c.execute("INSERT INTO cashflow.cheque_sheet (cheque_book_id, sheet, sheet_use) VALUES (%s, 7, 'Issued')", (book,))
                time.sleep(delay)
        except psycopg.Error as e:
            errors.append(type(e).__name__)

    threads = [threading.Thread(target=use_sheet, args=(0.5,)), threading.Thread(target=use_sheet, args=(0,))]
    for t in threads:
        t.start()
        time.sleep(0.1)
    for t in threads:
        t.join()
    assert errors == ["UniqueViolation"]


def test_closing_a_year_freezes_its_steps_but_not_its_open_instruments(db):
    with psycopg.connect(db, autocommit=True) as c:
        c.execute("SELECT cashflow.open_fiscal_year(1403, '2024-03-20', '2025-03-20')")
        iid = insert_instrument(c, 1403)
        insert_event(c, 1403, 1403, iid, 1)
        c.execute("SELECT cashflow.close_fiscal_year(1403)")
        with pytest.raises(psycopg.errors.RaiseException, match="closed"):
            insert_event(c, 1403, 1403, iid, 2, "RecordCleared", "Cleared")
        with pytest.raises(psycopg.errors.RaiseException):
            c.execute("DELETE FROM cashflow.instrument_event WHERE fiscal_year = 1403")
        # The cheque itself can still change state; the new step goes into the open year.
        c.execute("UPDATE cashflow.instrument SET state = 'Cleared', version = version + 1 WHERE id = %s", (iid,))
        insert_event(c, 1405, 1403, iid, 2, "RecordCleared", "Cleared")


def test_fiscal_years_may_not_overlap(db):
    with psycopg.connect(db) as c:
        c.execute("INSERT INTO reference.fiscal_year (id, starts_on, ends_on) VALUES (1405, '2026-03-21', '2027-03-20')")
        with pytest.raises(psycopg.errors.ExclusionViolation):
            c.execute("INSERT INTO reference.fiscal_year (id, starts_on, ends_on) VALUES (1406, '2027-03-01', '2028-03-19')")


def test_the_cashflow_service_role_cannot_read_another_services_schema(db):
    with psycopg.connect(db) as c:
        c.execute("SET ROLE cashflow_svc")
        c.execute("SELECT count(*) FROM cashflow.instrument")
        with pytest.raises(psycopg.errors.InsufficientPrivilege):
            c.execute("SELECT count(*) FROM reference.fiscal_year")


def test_a_rial_amount_has_no_exchange_rate(db):
    with psycopg.connect(db) as c:
        with pytest.raises(psycopg.errors.CheckViolation):
            c.execute(
                """INSERT INTO cashflow.instrument (origin_fiscal_year, id, direction, kind, amount, currency, rate_to_rial, amount_rial,
                       issue_date, counterparty_id, counterparty_name, purpose, state)
                   VALUES (1405, %s, 'Received', 'OrdinaryCheque', 10, 'IRR', 5, 10, '2026-04-01', %s, 'x', 'y', 'InCashDesk')""",
                (uuid.uuid4(), uuid.uuid4()))


def test_the_scripts_can_run_again_after_years_were_opened_by_an_administrator(db):
    # Every restart of deploy/docker-compose.yml re-runs apply.sh; it failed with "permission denied for table instrument_fy1405".
    params = psycopg.conninfo.conninfo_to_dict(db)
    env = dict(os.environ, PGHOST=params.get("host", ""), PGPORT=str(params.get("port", "5432")), PGUSER=params.get("user", "postgres"))
    result = subprocess.run([str(HERE / "apply.sh"), params["dbname"]], env=env, capture_output=True, text=True)
    assert result.returncode == 0, result.stderr
    with psycopg.connect(db) as c:
        owners = {r[0] for r in c.execute(
            "SELECT pg_get_userbyid(relowner) FROM pg_class WHERE relnamespace = 'cashflow'::regnamespace AND relname LIKE 'instrument%fy14%'")}
    assert owners == {"treasury_owner"}


def test_the_scripts_can_run_again_over_data_that_uses_the_newest_states_accounts_and_kinds(db):
    # Every start of the system runs all scripts again. An earlier script that puts back its own, shorter list of states, fixed accounts
    # or kinds must not stop on rows a later script allowed: found on 21 Nov 2026, when 031 refused to run again once a cheque was
    # «ثبت صیادی شد» (state of 033), so the system no longer started. A database of its own, because the rows must stay for the second run.
    params = psycopg.conninfo.conninfo_to_dict(db)
    name = params["dbname"] + "_restart"
    admin = psycopg.conninfo.make_conninfo(db, dbname="postgres")
    env = dict(os.environ, PGHOST=params.get("host", ""), PGPORT=str(params.get("port", "5432")), PGUSER=params.get("user", "postgres"))
    with psycopg.connect(admin, autocommit=True) as c:
        c.execute(f'DROP DATABASE IF EXISTS "{name}" WITH (FORCE)')
        c.execute(f'CREATE DATABASE "{name}"')
    try:
        subprocess.run([str(HERE / "apply.sh"), name], check=True, env=env, capture_output=True)
        with psycopg.connect(psycopg.conninfo.make_conninfo(db, dbname=name), autocommit=True) as c:
            c.execute("SELECT cashflow.open_fiscal_year(1405, '2026-03-21', '2027-03-20')")
            c.execute("SET ROLE cashflow_svc")
            for state in ("SayadRegistered", "InLegal"):                                   # states of 033
                insert_instrument(c, 1405, state=state)
            for key in ("ProtestedChequesInLegal", "GuaranteeChequesInLegal",              # fixed accounts of 035
                        "GuaranteeNotesForCompany", "NotesInCollection",                   # of 039 and 041
                        "FundsInTransit", "BankFees", "NotesPayable",                      # of 049 (transfers)
                        "GuaranteeChequesByCompany", "GuaranteeNotesByCompany"):           # and of 053 (payments)
                c.execute("INSERT INTO cashflow.voucher_account (account_key, ledger_account_code) VALUES (%s, '1')", (key,))
            c.execute(                                                                     # receipt kind of 039
                """INSERT INTO cashflow.receipt (fiscal_year, id, kind, number, receipt_date, payer_id, payer_name, payer_detail_code,
                       purpose_group_id, purpose_group_name, purpose, recorded_by, instrument_ids, total_rial, state, note_terms)
                   VALUES (1405, %s, 'Notes', 1, '2026-11-16', %s, 'الف', '200015', %s, 'تضمین', 'تضمین قرارداد', 'test', %s, 1000, 'Recorded',
                           '{"reason": "Guarantee", "form": "Paper", "maturity": "OnDemand"}')""",
                (uuid.uuid4(), uuid.uuid4(), uuid.uuid4(), [uuid.uuid4()]))
            c.execute("INSERT INTO cashflow.receipt_number (fiscal_year, kind, last_number) VALUES (1405, 'Notes', 1)")
            c.execute(                                                                     # deposit kind and Sheba of 036
                """INSERT INTO cashflow.receipt (fiscal_year, id, kind, number, receipt_date, payer_id, payer_name, payer_detail_code, purpose_group_id,
                       purpose_group_name, purpose, recorded_by, account_kind, account_id, deposit_method, amount, currency, total_rial, state, payer_sheba)
                   VALUES (1405, %s, 'BankDeposit', 1, '2026-11-18', %s, 'payer', '200015', %s, 'sales', 'sales', 'clerk', 'BankAccount', %s, 'Paya', 1000,
                           'IRR', 1000, 'Recorded', 'IR062960000000100324200001')""",
                (uuid.uuid4(), uuid.uuid4(), uuid.uuid4(), uuid.uuid4()))
            c.execute(                                                                     # «واریز به کارت بانک» of 048
                """INSERT INTO cashflow.receipt (fiscal_year, id, kind, number, receipt_date, payer_id, payer_name, payer_detail_code, purpose_group_id,
                       purpose_group_name, purpose, recorded_by, account_kind, account_id, deposit_method, amount, currency, total_rial, state)
                   VALUES (1405, %s, 'CardDeposit', 990077, '2026-11-20', %s, 'x', '200015', %s, 'y', 'y', 'test', 'PettyCashCard', %s, 'CardToCard',
                           10, 'IRR', 10, 'Recorded')""",
                (uuid.uuid4(), uuid.uuid4(), uuid.uuid4(), uuid.uuid4()))
            c.execute(                                                                     # voucher source of 054
                """INSERT INTO cashflow.voucher (fiscal_year, id, source, source_id, step, operation, voucher_date, lines, total_rial, confirmed_by, confirmed_at)
                   VALUES (1405, %s, 'PettyCash', %s, 0, 'پرداخت تنخواه گردان', '2026-11-29', '[]', 1, 'test', now())""", (uuid.uuid4(), uuid.uuid4()))
        with psycopg.connect(psycopg.conninfo.make_conninfo(db, dbname=name), autocommit=True) as c:
            c.execute("SET ROLE reference_svc")                                            # catalogue kind of 062
            c.execute("""INSERT INTO reference.catalogue_item (id, kind, name, name_key) VALUES (gen_random_uuid(), 'ChequeText', 'غیرقابل انتقال', 'غیرقابلانتقال')""")
        again = subprocess.run([str(HERE / "apply.sh"), name], env=env, capture_output=True, text=True)
        assert again.returncode == 0, again.stderr
        with psycopg.connect(psycopg.conninfo.make_conninfo(db, dbname=name)) as c:
            # After the last script every list is checked again: no constraint is left unchecked.
            assert c.execute("SELECT count(*) FROM pg_constraint WHERE connamespace IN ('cashflow'::regnamespace, 'reference'::regnamespace) "
                             "AND NOT convalidated").fetchone()[0] == 0
            c.execute("SET ROLE cashflow_svc")
            with pytest.raises(psycopg.errors.CheckViolation):
                insert_instrument(c, 1405, state="WithLawyer")
    finally:
        with psycopg.connect(admin, autocommit=True) as c:
            c.execute(f'DROP DATABASE IF EXISTS "{name}" WITH (FORCE)')


def test_a_name_is_unique_per_list_and_parent_and_a_currency_code_once(db):
    with psycopg.connect(db) as c:
        c.execute("SET ROLE reference_svc")
        country, a, b = uuid.uuid4(), uuid.uuid4(), uuid.uuid4()
        add = "INSERT INTO reference.catalogue_item (id, kind, parent_id, name, name_key, code) VALUES (%s, %s, %s, %s, %s, %s)"
        c.execute(add, (country, "Country", None, "ایران", "ایران", None))
        c.execute(add, (a, "Province", country, "فارس", "فارس", None))
        c.execute(add, (b, "Province", country, "اصفهان", "اصفهان", None))
        c.execute(add, (uuid.uuid4(), "City", a, "نیک‌آباد", "نیکآباد", None))
        c.execute(add, (uuid.uuid4(), "City", b, "نیک‌آباد", "نیکآباد", None))  # same name, other province: allowed
        c.execute(add, (uuid.uuid4(), "Currency", None, "دلار", "دلار", "USD"))
        with pytest.raises(psycopg.errors.UniqueViolation):
            with c.transaction():
                c.execute(add, (uuid.uuid4(), "Country", None, "ايران", "ایران", None))  # same key, no parent
        with pytest.raises(psycopg.errors.UniqueViolation):
            with c.transaction():
                c.execute(add, (uuid.uuid4(), "Currency", None, "دلار آمریکا", "دلارآمریکا", "USD"))
        with pytest.raises(psycopg.errors.CheckViolation):
            with c.transaction():
                c.execute(add, (uuid.uuid4(), "City", None, "کرج", "کرج", None))  # a city needs its province


def test_the_reference_service_role_cannot_read_the_cashflow_schema(db):
    with psycopg.connect(db) as c:
        c.execute("SET ROLE reference_svc")
        with pytest.raises(psycopg.errors.InsufficientPrivilege):
            c.execute("SELECT count(*) FROM cashflow.instrument")


def test_the_accounts_service_role_owns_bank_accounts_and_sees_no_other_schema(db):
    with psycopg.connect(db) as c:
        c.execute("SET ROLE accounts_svc")
        main = uuid.uuid4()
        add = """INSERT INTO accounts.bank_account (id, account_number, number_key, bank_id, currency, main_account_id, ledger_account,
                     collection_priority, is_facility, is_active) VALUES (%s, %s, %s, %s, 'IRR', %s, '1103', NULL, false, true)"""
        c.execute(add, (main, "0101-1", "01011", uuid.uuid4(), None))
        c.execute(add, (uuid.uuid4(), "0101-2", "01012", uuid.uuid4(), main))
        with pytest.raises(psycopg.errors.UniqueViolation):
            with c.transaction():
                c.execute(add, (uuid.uuid4(), "0101 1", "01011", uuid.uuid4(), None))  # same number, other spelling
        with pytest.raises(psycopg.errors.UniqueViolation):
            with c.transaction():
                c.execute(add, (uuid.uuid4(), "0101-3", "01013", uuid.uuid4(), main))  # second backup of the same main
        with pytest.raises(psycopg.errors.InsufficientPrivilege):
            with c.transaction():
                c.execute("SELECT count(*) FROM reference.catalogue_item")


def test_collection_priority_is_a_number_from_1_to_5(db):
    # Owner's report of 11 Nov 2026, item 15 (008_accounts_collection_priority.sql).
    with psycopg.connect(db) as c:
        c.execute("SET ROLE accounts_svc")
        add = """INSERT INTO accounts.bank_account (id, account_number, number_key, bank_id, currency, ledger_account,
                     collection_priority, is_facility, is_active) VALUES (%s, %s, %s, %s, 'IRR', '1103', %s, false, true)"""
        c.execute(add, (uuid.uuid4(), "777-1", "7771", uuid.uuid4(), 1))
        c.execute(add, (uuid.uuid4(), "777-5", "7775", uuid.uuid4(), 5))
        with pytest.raises(psycopg.errors.CheckViolation):
            with c.transaction():
                c.execute(add, (uuid.uuid4(), "777-6", "7776", uuid.uuid4(), 6))


def test_an_old_yes_no_priority_becomes_priority_1(db):
    # A database created before 008 (e.g. the owner's test PC) has a boolean column; the script turns "yes" into 1, "no" into none.
    # Runs inside one transaction that is rolled back (DDL is transactional in PostgreSQL).
    script = (HERE / "008_accounts_collection_priority.sql").read_text(encoding="utf-8")
    with psycopg.connect(db) as c:
        c.execute("ALTER TABLE accounts.bank_account DROP CONSTRAINT bank_account_collection_priority_range")
        c.execute("ALTER TABLE accounts.bank_account ALTER COLUMN collection_priority TYPE boolean USING collection_priority IS NOT NULL")
        yes, no = uuid.uuid4(), uuid.uuid4()
        add = """INSERT INTO accounts.bank_account (id, account_number, number_key, bank_id, currency, ledger_account,
                     collection_priority, is_facility, is_active) VALUES (%s, %s, %s, %s, 'IRR', '1103', %s, false, true)"""
        c.execute(add, (yes, "888-1", "8881", uuid.uuid4(), True))
        c.execute(add, (no, "888-2", "8882", uuid.uuid4(), False))
        c.execute(script)
        c.execute(script)  # safe to run again
        got = dict(c.execute("SELECT id, collection_priority FROM accounts.bank_account WHERE id IN (%s, %s)", (yes, no)).fetchall())
        assert got == {yes: 1, no: None}
        c.rollback()


def test_the_reference_service_may_delete_an_unused_entry_but_not_one_with_entries_under_it(db):
    # Owner's report of 11 Nov 2026, items 6 and 9 (007_reference_catalogue_corrections.sql).
    with psycopg.connect(db) as c:
        c.execute("SET ROLE reference_svc")
        add = "INSERT INTO reference.catalogue_item (id, kind, parent_id, name, name_key, code) VALUES (%s, %s, %s, %s, %s, %s)"
        country, province, bank = uuid.uuid4(), uuid.uuid4(), uuid.uuid4()
        c.execute(add, (country, "Country", None, "کشور آزمایشی", "کشورآزمایشی", None))
        c.execute(add, (province, "Province", country, "استان آزمایشی", "استانآزمایشی", None))
        c.execute(add, (bank, "Bank", None, "بانک آزمایشی", "بانکآزمایشی", None))
        assert c.execute("SELECT in_use FROM reference.catalogue_item WHERE id = %s", (bank,)).fetchone()[0] is False
        c.execute("DELETE FROM reference.catalogue_item WHERE id = %s", (bank,))
        with pytest.raises(psycopg.errors.ForeignKeyViolation):
            with c.transaction():
                c.execute("DELETE FROM reference.catalogue_item WHERE id = %s", (country,))


def test_entries_named_by_existing_bank_accounts_are_marked_in_use_by_the_upgrade(db):
    # 007 catches up databases where bank accounts were saved before in_use existed. Rolled back afterwards.
    script = (HERE / "007_reference_catalogue_corrections.sql").read_text(encoding="utf-8")
    with psycopg.connect(db) as c:
        add = "INSERT INTO reference.catalogue_item (id, kind, parent_id, name, name_key, code) VALUES (%s, %s, %s, %s, %s, %s)"
        bank, other, eur = uuid.uuid4(), uuid.uuid4(), uuid.uuid4()
        c.execute(add, (bank, "Bank", None, "بانک قدیمی", "بانکقدیمی", None))
        c.execute(add, (other, "Bank", None, "بانک بی‌حساب", "بانکبیحساب", None))
        c.execute("DELETE FROM reference.catalogue_item WHERE code = 'EUR'")
        c.execute(add, (eur, "Currency", None, "یورو", "یورو", "EUR"))
        c.execute("""INSERT INTO accounts.bank_account (id, account_number, number_key, bank_id, currency, ledger_account,
                     collection_priority, is_facility, is_active) VALUES (%s, '999-1', '9991', %s, 'EUR', '1103', NULL, false, true)""",
                  (uuid.uuid4(), bank))
        c.execute(script)
        got = dict(c.execute("SELECT id, in_use FROM reference.catalogue_item WHERE id IN (%s, %s, %s)", (bank, other, eur)).fetchall())
        assert got == {bank: True, other: False, eur: True}
        c.rollback()


def test_a_purpose_group_keeps_its_reference_and_its_purposes(db):
    # 009_reference_purposes.sql: a reference named by a group and a group with purposes cannot be deleted; same description once per direction.
    with psycopg.connect(db) as c:
        c.execute("SET ROLE reference_svc")
        ref, group, purpose = uuid.uuid4(), uuid.uuid4(), uuid.uuid4()
        c.execute("INSERT INTO reference.catalogue_item (id, kind, name, name_key) VALUES (%s, 'Reference', 'شماره آزمایشی', 'شمارهآزمایشی')", (ref,))
        add = """INSERT INTO reference.purpose_group (id, number, direction, name, name_key, ledger_account, reference1_id)
                 VALUES (%s, %s, %s, %s, %s, '2101', %s)"""
        c.execute(add, (group, 900001, "Receipt", "گروه آزمایشی", "گروهآزمایشی", ref))
        c.execute(add, (uuid.uuid4(), 900002, "Payment", "گروه آزمایشی", "گروهآزمایشی", None))  # other direction: allowed
        c.execute("INSERT INTO reference.purpose (id, group_id, name, name_key) VALUES (%s, %s, 'بابت آزمایشی', 'بابتآزمایشی')", (purpose, group))
        with pytest.raises(psycopg.errors.UniqueViolation):
            with c.transaction():
                c.execute(add, (uuid.uuid4(), 900003, "Receipt", "گروه  آزمایشی", "گروهآزمایشی", None))
        with pytest.raises(psycopg.errors.ForeignKeyViolation):
            with c.transaction():
                c.execute("DELETE FROM reference.catalogue_item WHERE id = %s", (ref,))
        with pytest.raises(psycopg.errors.ForeignKeyViolation):
            with c.transaction():
                c.execute("DELETE FROM reference.purpose_group WHERE id = %s", (group,))
        c.execute("DELETE FROM reference.purpose WHERE id = %s", (purpose,))
        c.execute("DELETE FROM reference.purpose_group WHERE id = %s", (group,))


def test_departments_requesters_and_beneficiaries_keep_their_rules(db):
    # 012_reference_organization.sql: numbers once, a department with requesters stays, Sheba shape, account number needs a bank.
    with psycopg.connect(db) as c:
        c.execute("SET ROLE reference_svc")
        dep = uuid.uuid4()
        c.execute("INSERT INTO reference.department (id, number, name, name_key, cost_centers) VALUES (%s, 990001, 'بخش آزمایشی', 'بخشآزمایشی', '{770100}')", (dep,))
        c.execute("INSERT INTO reference.requester (id, number, full_name, department_id, cost_center) VALUES (%s, 990001, 'شخص', %s, '770100')", (uuid.uuid4(), dep))
        with pytest.raises(psycopg.errors.UniqueViolation):
            with c.transaction():
                c.execute("INSERT INTO reference.department (id, number, name, name_key) VALUES (%s, 990001, 'دیگر', 'دیگر')", (uuid.uuid4(),))
        with pytest.raises(psycopg.errors.ForeignKeyViolation):
            with c.transaction():
                c.execute("DELETE FROM reference.department WHERE id = %s", (dep,))
        add = "INSERT INTO reference.beneficiary (id, detail_code, legal_name, account_number, sheba) VALUES (%s, %s, 'ذینفع', %s, %s)"
        c.execute(add, (uuid.uuid4(), "990001", None, "IR460120000000003123456789"))
        with pytest.raises(psycopg.errors.CheckViolation):
            with c.transaction():
                c.execute(add, (uuid.uuid4(), "990002", None, "IR4601"))
        with pytest.raises(psycopg.errors.CheckViolation):
            with c.transaction():
                c.execute(add, (uuid.uuid4(), "990003", "0101-55", None))  # account number without its bank
        with pytest.raises(psycopg.errors.UniqueViolation):
            with c.transaction():
                c.execute(add, (uuid.uuid4(), "990001", None, None))  # one beneficiary per تفصیل


def test_petty_cash_amounts_fit_together_and_one_per_holder(db):
    # 013_accounts_petty_cash.sql
    with psycopg.connect(db) as c:
        c.execute("SET ROLE accounts_svc")
        add = """INSERT INTO accounts.petty_cash (id, holder_detail, ledger_account, amount, settle_limit, pay_ceiling, recovery)
                 VALUES (%s, %s, '1102', %s, %s, %s, 'Cash')"""
        c.execute(add, (uuid.uuid4(), "880001", 1000, 800, 100))
        with pytest.raises(psycopg.errors.CheckViolation):
            with c.transaction():
                c.execute(add, (uuid.uuid4(), "880002", 1000, 1001, 100))
        with pytest.raises(psycopg.errors.CheckViolation):
            with c.transaction():
                c.execute(add, (uuid.uuid4(), "880003", 1000, 800, 1001))
        with pytest.raises(psycopg.errors.UniqueViolation):
            with c.transaction():
                c.execute(add, (uuid.uuid4(), "880001", 1000, 800, 100))


def test_a_cheque_type_once_per_account_and_kept_while_a_book_uses_it(db):
    # 014_cashflow_cheque_formats.sql
    with psycopg.connect(db) as c:
        c.execute("SET ROLE cashflow_svc")
        account, fmt = uuid.uuid4(), uuid.uuid4()
        add = "INSERT INTO cashflow.cheque_format (id, number, bank_account_id, print_type) VALUES (%s, %s, %s, %s)"
        c.execute(add, (fmt, 970001, account, "NewLarge"))
        with pytest.raises(psycopg.errors.UniqueViolation):
            with c.transaction():
                c.execute(add, (uuid.uuid4(), 970002, account, "NewLarge"))
        c.execute("INSERT INTO cashflow.cheque_format_image (format_id, data) VALUES (%s, %s)", (fmt, b"\x89PNG"))
        c.execute("INSERT INTO cashflow.cheque_book (id, bank_account_id, first_sheet, last_sheet, format_id) VALUES (%s, %s, 1, 10, %s)", (uuid.uuid4(), account, fmt))
        with pytest.raises(psycopg.errors.ForeignKeyViolation):
            with c.transaction():
                c.execute("DELETE FROM cashflow.cheque_format WHERE id = %s", (fmt,))


def test_sayad_numbers_of_a_cheque_book_come_together_or_not_at_all(db):
    # 015_cashflow_cheque_book_sayad.sql: 8 middle digits and a 4-digit first serial; old books may have neither.
    with psycopg.connect(db) as c:
        c.execute("SET ROLE cashflow_svc")
        add = "INSERT INTO cashflow.cheque_book (id, bank_account_id, serial, first_sheet, last_sheet, sayad_middle, sayad_first) VALUES (%s, %s, '1234', 567801, 567850, %s, %s)"
        c.execute(add, (uuid.uuid4(), uuid.uuid4(), "12345678", 1))
        c.execute(add, (uuid.uuid4(), uuid.uuid4(), None, None))
        for middle, first in [("12345678", None), ("1234567", 1), ("12345678", 10000)]:
            with pytest.raises(psycopg.errors.CheckViolation):
                with c.transaction():
                    c.execute(add, (uuid.uuid4(), uuid.uuid4(), middle, first))


def test_books_registered_before_the_size_rule_with_another_size_become_partly_used(db):
    # 016_cashflow_cheque_book_partly_used.sql: a new book has 25, 50 or 100 sheets (owner, 12 Nov 2026); an older 30-sheet book is
    # marked partly used so that it can still be corrected. Rolled back at the end.
    script = (HERE / "016_cashflow_cheque_book_partly_used.sql").read_text(encoding="utf-8")
    with psycopg.connect(db) as c:
        add = "INSERT INTO cashflow.cheque_book (id, bank_account_id, serial, first_sheet, last_sheet) VALUES (%s, %s, '1234', 567801, %s)"
        full, odd = uuid.uuid4(), uuid.uuid4()
        c.execute(add, (full, uuid.uuid4(), 567850))
        c.execute(add, (odd, uuid.uuid4(), 567830))
        c.execute(script)
        c.execute(script)  # safe to run again
        got = dict(c.execute("SELECT id, partly_used FROM cashflow.cheque_book WHERE id IN (%s, %s)", (full, odd)).fetchall())
        assert got == {full: False, odd: True}
        c.rollback()


def test_a_cheque_book_keeps_the_digits_of_its_serial(db):
    # 017_cashflow_cheque_book_serial_digits.sql: 056780 is stored as 56780 with 6 digits (owner, 12 Nov 2026); empty for older books.
    with psycopg.connect(db) as c:
        c.execute("SET ROLE cashflow_svc")
        add = "INSERT INTO cashflow.cheque_book (id, bank_account_id, serial, first_sheet, last_sheet, serial_digits) VALUES (%s, %s, '1234', 56701, 56725, %s)"
        c.execute(add, (uuid.uuid4(), uuid.uuid4(), 6))
        c.execute(add, (uuid.uuid4(), uuid.uuid4(), None))
        with pytest.raises(psycopg.errors.CheckViolation):
            with c.transaction():
                c.execute(add, (uuid.uuid4(), uuid.uuid4(), 0))


def test_petty_cash_ceiling_at_most_limit_below_amount_and_top_up_by_card(db):
    # 018_accounts_petty_cash_and_cash_desk_details.sql (owner's report no. 2, items 4, 11, 12, 13).
    with psycopg.connect(db) as c:
        c.execute("SET ROLE accounts_svc")
        add = """INSERT INTO accounts.petty_cash (id, holder_detail, ledger_account, amount, settle_limit, pay_ceiling, recovery, created_on, keeping)
                 VALUES (%s, %s, '1102', %s, %s, %s, %s, '2026-11-13', '{"Cash": true}')"""
        c.execute(add, (uuid.uuid4(), "881001", 1000, 800, 800, "BankCard"))
        for holder, amount, limit, ceiling in [("881002", 1000, 1000, 100), ("881003", 1000, 500, 600)]:
            with pytest.raises(psycopg.errors.CheckViolation):
                with c.transaction():
                    c.execute(add, (uuid.uuid4(), holder, amount, limit, ceiling, "Cash"))
        with pytest.raises(psycopg.errors.CheckViolation):
            with c.transaction():
                c.execute(add, (uuid.uuid4(), "881004", 1000, 800, 100, "Transfer"))
        c.rollback()


def test_a_beneficiary_keeps_a_ten_or_eleven_digit_national_id_and_a_ten_digit_postal_code(db):
    # 019_reference_beneficiary_identity.sql (owner's report no. 2, item 7).
    with psycopg.connect(db) as c:
        c.execute("SET ROLE reference_svc")
        add = """INSERT INTO reference.beneficiary (id, detail_code, legal_name, person_kind, national_id, postal_code)
                 VALUES (%s, %s, 'ذینفع', %s, %s, %s)"""
        c.execute(add, (uuid.uuid4(), "882001", "Natural", "0084575948", "1234567890"))
        c.execute(add, (uuid.uuid4(), "882002", "Legal", "10101010103", None))
        for detail, kind, nid, postal in [("882003", "Other", "0084575948", None), ("882004", "Natural", "12345", None), ("882005", "Natural", "0084575948", "123")]:
            with pytest.raises(psycopg.errors.CheckViolation):
                with c.transaction():
                    c.execute(add, (uuid.uuid4(), detail, kind, nid, postal))
        c.rollback()


def test_a_requester_may_have_no_department_and_keeps_its_staff_detail(db):
    # 020_reference_requester_person.sql (owner, 13 Nov 2026: Iran Nazho Co. has no departments).
    with psycopg.connect(db) as c:
        c.execute("SET ROLE reference_svc")
        c.execute("INSERT INTO reference.requester (id, number, full_name, department_id, cost_center, person_detail) VALUES (%s, 883001, 'علی', NULL, '770100', '600046')",
                  (uuid.uuid4(),))
        c.rollback()


def test_a_bank_account_knows_whether_it_is_in_use_and_unused_ones_can_be_deleted(db):
    # 021_accounts_bank_account_in_use.sql (owner's report no. 3, item 1).
    with psycopg.connect(db) as c:
        c.execute("SET ROLE accounts_svc")
        acc = uuid.uuid4()
        c.execute("""INSERT INTO accounts.bank_account (id, account_number, number_key, bank_id, currency, ledger_account, is_facility, is_active)
                     VALUES (%s, '884-1', '8841', %s, 'IRR', '1103', false, true)""", (acc, uuid.uuid4()))
        assert c.execute("SELECT in_use FROM accounts.bank_account WHERE id = %s", (acc,)).fetchone()[0] is False
        c.execute("DELETE FROM accounts.bank_account WHERE id = %s", (acc,))
        c.rollback()


def test_a_standard_cheque_type_has_no_account_and_each_print_type_once(db):
    # 022_cashflow_standard_cheque_format.sql (owner's report no. 3, item 3).
    with psycopg.connect(db) as c:
        c.execute("SET ROLE cashflow_svc")
        add = "INSERT INTO cashflow.cheque_format (id, number, bank_account_id, print_type) VALUES (%s, %s, %s, %s)"
        c.execute(add, (uuid.uuid4(), 980001, None, "NewestSmall"))
        c.execute(add, (uuid.uuid4(), 980004, None, "Standard"))  # 023: the Standard print type
        c.execute(add, (uuid.uuid4(), 980002, uuid.uuid4(), "NewestSmall"))
        with pytest.raises(psycopg.errors.UniqueViolation):
            with c.transaction():
                c.execute(add, (uuid.uuid4(), 980003, None, "NewestSmall"))
        c.rollback()


def test_an_opening_balance_once_per_account_and_year_and_cash_never_below_zero(db):
    # 024_accounts_opening_balances.sql (owner, 14 Nov 2026).
    with psycopg.connect(db) as c:
        c.execute("SET ROLE accounts_svc")
        add = """INSERT INTO accounts.opening_balance (id, account_kind, account_id, fiscal_year, balance_date, amount, rial_equivalent)
                 VALUES (%s, %s, %s, 1405, '2026-11-15', %s, %s)"""
        bank = uuid.uuid4()
        c.execute(add, (uuid.uuid4(), "BankAccount", bank, -100, None))  # a bank account may be overdrawn
        with pytest.raises(psycopg.errors.UniqueViolation):
            with c.transaction():
                c.execute(add, (uuid.uuid4(), "BankAccount", bank, 5, None))
        with pytest.raises(psycopg.errors.CheckViolation):
            with c.transaction():
                c.execute(add, (uuid.uuid4(), "CashDesk", uuid.uuid4(), -1, None))
        c.rollback()


def test_receipts_are_partitioned_numbered_once_per_kind_and_read_only_in_a_closed_year(db):
    # 025_cashflow_receipts.sql (owner, 14 Nov 2026: receipts of cash, bank deposits, cheques and notes).
    add = """INSERT INTO cashflow.receipt (fiscal_year, id, kind, number, receipt_date, payer_id, payer_name, payer_detail_code,
                 purpose_group_id, purpose_group_name, purpose, recorded_by, account_kind, account_id, deposit_method, amount, currency,
                 instrument_ids, total_rial, state)
             VALUES (%s, %s, %s, %s, %s, %s, 'الف', '200015', %s, 'فروش', 'فروش', 'test', %s, %s, %s, %s, %s, %s, %s, 'Recorded')"""
    with psycopg.connect(db) as c:
        names = {r[0] for r in c.execute("SELECT relname FROM pg_class WHERE relname LIKE 'receipt_fy14%'")}
        assert {"receipt_fy1404", "receipt_fy1405"} <= names
        c.execute("SET ROLE cashflow_svc")

        def cash(year, number, day, account_kind="CashDesk", method=None):
            c.execute(add, (year, uuid.uuid4(), "Cash", number, day, uuid.uuid4(), uuid.uuid4(), account_kind, uuid.uuid4(), method, 1000, "IRR", [], 1000))

        cash(1405, 1, date(2026, 11, 14))
        with pytest.raises(psycopg.errors.UniqueViolation):
            with c.transaction():
                cash(1405, 1, date(2026, 11, 15))
        with pytest.raises(psycopg.errors.CheckViolation):  # cash goes into a cash desk
            with c.transaction():
                cash(1405, 2, date(2026, 11, 15), "BankAccount", "Pos")
        with pytest.raises(psycopg.errors.CheckViolation):  # a receipt of cheques names them
            with c.transaction():
                c.execute(add, (1405, uuid.uuid4(), "Instruments", 1, date(2026, 11, 15), uuid.uuid4(), uuid.uuid4(), None, None, None, None, None, [], 1000))
        c.execute(add, (1405, uuid.uuid4(), "Instruments", 1, date(2026, 11, 15), uuid.uuid4(), uuid.uuid4(), None, None, None, None, None, [uuid.uuid4()], 1000))
        c.execute("""INSERT INTO cashflow.receipt_number (fiscal_year, kind, last_number) VALUES (1405, 'Cash', 1)
                     ON CONFLICT (fiscal_year, kind) DO UPDATE SET last_number = cashflow.receipt_number.last_number + 1""")
        cash(1404, 1, date(2025, 11, 14))
        c.commit()

    with psycopg.connect(db, autocommit=True) as c:
        c.execute("SELECT cashflow.close_fiscal_year(1404)")
    try:
        with psycopg.connect(db) as c:
            with pytest.raises(psycopg.errors.RaiseException):
                c.execute("UPDATE cashflow.receipt SET state = 'Cancelled', cancelled_on = receipt_date, cancel_reason = 'x' WHERE fiscal_year = 1404")
    finally:
        with psycopg.connect(db, autocommit=True) as c:
            c.execute("UPDATE cashflow.fiscal_period SET status = 'Open' WHERE fiscal_year = 1404")
            for t in ("cashflow.instrument_event_fy1404", "cashflow.receipt_fy1404", "cashflow.voucher_fy1404", "cashflow.instrument_file_fy1404", "cashflow.bank_transfer_fy1404",
                      "requests.payment_request_fy1404", "requests.request_file_fy1404"):
                c.execute(f"DROP TRIGGER IF EXISTS closed_year_guard ON {t}")


def test_payment_requests_have_their_own_schema_numbers_and_closed_years(db):
    # 026_requests.sql (owner, 15 Nov 2026: payment requests).
    add = """INSERT INTO requests.payment_request (fiscal_year, id, number, request_date, requester_id, requester_name, beneficiary_id,
                 beneficiary_detail_code, beneficiary_name, purpose_group_id, purpose_group_name, purpose, amount, currency, method, priority,
                 transfer_account, card_number, state, recorded_by)
             VALUES (%s, %s, %s, %s, %s, 'الف', %s, '300200', 'ب', %s, 'خرید', 'خرید', %s, 'IRR', %s, 1, %s, %s, 'Registered', 'test')"""
    with psycopg.connect(db) as c:
        names = {r[0] for r in c.execute("SELECT relname FROM pg_class WHERE relname LIKE 'payment_request_fy14%'")}
        assert {"payment_request_fy1404", "payment_request_fy1405"} <= names
        c.execute("SET ROLE requests_svc")

        def request(number, method="Cash", transfer=None, card=None, amount=1000, year=1405, day=date(2026, 11, 15)):
            c.execute(add, (year, uuid.uuid4(), number, day, uuid.uuid4(), uuid.uuid4(), uuid.uuid4(), amount, method, transfer, card))

        request(1)
        for bad, error in (
            (lambda: request(1), psycopg.errors.UniqueViolation),             # one number per year
            (lambda: request(2, "Transfer"), psycopg.errors.CheckViolation),  # a transfer names the receiving account
            (lambda: request(3, card="6037991234567893"), psycopg.errors.CheckViolation),  # a card only for card-to-card
            (lambda: request(4, amount=10.5), psycopg.errors.CheckViolation),  # Rial amounts are whole
        ):
            with pytest.raises(error):
                with c.transaction():
                    bad()
        with pytest.raises(psycopg.errors.InsufficientPrivilege):  # the service cannot read another service's schema
            with c.transaction():
                c.execute("SELECT 1 FROM cashflow.receipt")
        request(1, year=1404, day=date(2025, 11, 15))
        c.commit()

    with psycopg.connect(db, autocommit=True) as c:
        c.execute("SELECT cashflow.close_fiscal_year(1404)")
    try:
        with psycopg.connect(db) as c:
            with pytest.raises(psycopg.errors.RaiseException):
                c.execute("UPDATE requests.payment_request SET priority = 2 WHERE fiscal_year = 1404")
    finally:
        with psycopg.connect(db, autocommit=True) as c:
            c.execute("UPDATE cashflow.fiscal_period SET status = 'Open' WHERE fiscal_year = 1404")
            for t in ("cashflow.instrument_event_fy1404", "cashflow.receipt_fy1404", "cashflow.voucher_fy1404", "cashflow.instrument_file_fy1404", "cashflow.bank_transfer_fy1404",
                      "requests.payment_request_fy1404", "requests.request_file_fy1404"):
                c.execute(f"DROP TRIGGER IF EXISTS closed_year_guard ON {t}")


def test_bank_account_types_and_one_account_per_bank_card(db):
    # 027_accounts_bank_account_types.sql (owner's report no. 4, items 1, 2 and 4).
    add = """INSERT INTO accounts.bank_account (id, account_number, number_key, bank_id, currency, ledger_account, collection_priority, is_facility,
                 is_active, account_type, term) VALUES (%s, %s, %s, %s, %s, '1103', NULL, false, true, %s, %s)"""
    with psycopg.connect(db) as c:
        c.execute("SET ROLE accounts_svc")
        a = uuid.uuid4()
        c.execute(add, (a, "T-1", "9901", uuid.uuid4(), "IRR", "ShortTermDeposit", "SixMonths"))
        assert c.execute("SELECT account_type FROM accounts.bank_account WHERE number_key = '9901'").fetchone()[0] == "ShortTermDeposit"
        for row, error in (
            (("T-2", "9902", "IRR", "ShortTermDeposit", None), psycopg.errors.CheckViolation),       # a short-term deposit has its term
            (("T-3", "9903", "USD", "ShortTermDeposit", "Ordinary"), psycopg.errors.CheckViolation),  # and is in Rial
            (("T-4", "9904", "IRR", "SavingsQardHasan", "Ordinary"), psycopg.errors.CheckViolation),  # only short-term deposits have a term
        ):
            with pytest.raises(error):
                with c.transaction():
                    c.execute(add, (uuid.uuid4(), row[0], row[1], uuid.uuid4(), row[2], row[3], row[4]))
        card = "INSERT INTO accounts.bank_card (card_number, bank_account_id, holder_name, position) VALUES (%s, %s, 'x', 0)"
        c.execute(card, ("6037991234567893", a))
        b = uuid.uuid4()
        c.execute(add, (b, "T-5", "9905", uuid.uuid4(), "IRR", "CurrentQardHasan", None))
        with pytest.raises(psycopg.errors.UniqueViolation):
            with c.transaction():
                c.execute(card, ("6037991234567893", b))
        c.execute("DELETE FROM accounts.bank_account WHERE id = %s", (a,))  # cards go with their account
        assert c.execute("SELECT count(*) FROM accounts.bank_card WHERE card_number = '6037991234567893'").fetchone()[0] == 0
        c.rollback()


def test_a_voucher_is_confirmed_once_per_receipt_or_cheque_step_and_read_only_in_a_closed_year(db):
    # 030_cashflow_vouchers.sql (owner's report no. 4, item 8: "one voucher for each receipt or operation, Treasurer confirms").
    add = """INSERT INTO cashflow.voucher (fiscal_year, id, source, source_id, step, operation, voucher_date, lines, total_rial, confirmed_by, confirmed_at)
             VALUES (%s, %s, %s, %s, %s, 'دریافت نقدی', %s, '[]', 1000, 'treasurer', now())"""
    with psycopg.connect(db) as c:
        names = {r[0] for r in c.execute("SELECT relname FROM pg_class WHERE relname LIKE 'voucher_fy14%'")}
        assert {"voucher_fy1404", "voucher_fy1405"} <= names
        c.execute("SET ROLE cashflow_svc")
        receipt, cheque = uuid.uuid4(), uuid.uuid4()
        c.execute(add, (1405, uuid.uuid4(), "Receipt", receipt, 0, date(2026, 11, 15)))
        c.execute(add, (1405, uuid.uuid4(), "ChequeStep", cheque, 2, date(2026, 11, 15)))
        for row, error in (
            (("Receipt", receipt, 0), psycopg.errors.UniqueViolation),    # one voucher per receipt
            (("ChequeStep", cheque, 2), psycopg.errors.UniqueViolation),  # and per cheque step
            (("Receipt", uuid.uuid4(), 1), psycopg.errors.CheckViolation),  # a receipt's voucher is step 0
            (("ChequeStep", uuid.uuid4(), 0), psycopg.errors.CheckViolation),
        ):
            with pytest.raises(error):
                with c.transaction():
                    c.execute(add, (1405, uuid.uuid4(), row[0], row[1], row[2], date(2026, 11, 15)))
        with pytest.raises(psycopg.errors.InsufficientPrivilege):  # a confirmed voucher is never changed by the service
            with c.transaction():
                c.execute("UPDATE cashflow.voucher SET total_rial = 1")
        c.execute("INSERT INTO cashflow.voucher_account (account_key, ledger_account_code) VALUES ('ChequesInCollection', '1202')")
        with pytest.raises(psycopg.errors.CheckViolation):
            with c.transaction():
                c.execute("INSERT INTO cashflow.voucher_account (account_key, ledger_account_code) VALUES ('Other', '1')")
        c.execute(add, (1404, uuid.uuid4(), "Receipt", uuid.uuid4(), 0, date(2025, 11, 15)))
        c.commit()

    with psycopg.connect(db, autocommit=True) as c:
        c.execute("SELECT cashflow.close_fiscal_year(1404)")
    try:
        with psycopg.connect(db) as c:
            with pytest.raises(psycopg.errors.RaiseException):
                c.execute(add, (1404, uuid.uuid4(), "Receipt", uuid.uuid4(), 0, date(2025, 11, 16)))
    finally:
        with psycopg.connect(db, autocommit=True) as c:
            c.execute("UPDATE cashflow.fiscal_period SET status = 'Open' WHERE fiscal_year = 1404")
            for t in ("cashflow.instrument_event_fy1404", "cashflow.receipt_fy1404", "cashflow.voucher_fy1404", "cashflow.instrument_file_fy1404", "cashflow.bank_transfer_fy1404",
                      "requests.payment_request_fy1404", "requests.request_file_fy1404"):
                c.execute(f"DROP TRIGGER IF EXISTS closed_year_guard ON {t}")


def test_received_cheques_can_come_back_from_the_bank_be_replaced_or_cancelled_and_steps_keep_details(db):
    # 031_cashflow_cheque_steps.sql (owner's item 14, answers to Q30-Q35 of 15 Nov 2026).
    with psycopg.connect(db) as c:
        c.execute("SET ROLE cashflow_svc")
        iid = insert_instrument(c, 1405)
        for state in ("ReturnedFromBank", "Replaced", "Cancelled"):
            c.execute("UPDATE cashflow.instrument SET state = %s WHERE id = %s", (state, iid))
        with pytest.raises(psycopg.errors.CheckViolation):
            with c.transaction():
                c.execute("UPDATE cashflow.instrument SET state = 'Lost' WHERE id = %s", (iid,))
        c.execute("""INSERT INTO cashflow.instrument_event (fiscal_year, instrument_year, instrument_id, seq, action, from_state, to_state, event_date, user_id,
                         reference, note, details)
                     VALUES (1405, 1405, %s, 99, 'Cancel', 'InCashDesk', 'Cancelled', '2026-11-15', 'treasurer', 'M-12', 'bad debt',
                             '{"documentDate": "2026-11-14"}')""", (iid,))
        assert c.execute("SELECT details->>'documentDate' FROM cashflow.instrument_event WHERE instrument_id = %s AND seq = 99", (iid,)).fetchone()[0] == "2026-11-14"
        c.execute("INSERT INTO cashflow.voucher_account (account_key, ledger_account_code) VALUES ('BadDebts', '8101') ON CONFLICT DO NOTHING")
        assert c.execute("SELECT column_name FROM information_schema.columns WHERE table_schema = 'cashflow' AND table_name = 'receipt' "
                         "AND column_name = 'replaced_instrument_id'").fetchone() is not None
        c.rollback()


def test_received_cheques_can_be_registered_in_sayad_and_handed_to_the_lawyer(db):
    # 033_cashflow_cheque_status.sql (owner, 18 Nov 2026: the latest status of a received cheque).
    with psycopg.connect(db) as c:
        c.execute("SET ROLE cashflow_svc")
        iid = insert_instrument(c, 1405)
        for state in ("SayadRegistered", "DepositedForCollection", "Bounced", "InLegal", "Replaced"):
            c.execute("UPDATE cashflow.instrument SET state = %s WHERE id = %s", (state, iid))
        with pytest.raises(psycopg.errors.CheckViolation):
            with c.transaction():
                c.execute("UPDATE cashflow.instrument SET state = 'WithLawyer' WHERE id = %s", (iid,))
        index = c.execute("SELECT indexdef FROM pg_indexes WHERE schemaname = 'cashflow' AND indexname = 'instrument_due'").fetchone()
        assert index is not None and "SayadRegistered" in index[0]
        c.rollback()


def test_an_issued_cheque_keeps_the_moment_and_user_of_its_sayad_tick(db):
    # 042_cashflow_issued_cheque_sayad_tick.sql (owner, 15 Nov 2026: «ثبت صیادی شد» before an issued cheque goes to its beneficiary).
    with psycopg.connect(db) as c:
        c.execute("SET ROLE cashflow_svc")
        iid = insert_instrument(c, 1405, state="Issued", direction="Issued")
        assert c.execute("SELECT sayad_registered_at, sayad_registered_by FROM cashflow.instrument WHERE id = %s", (iid,)).fetchone() == (None, None)
        c.execute("UPDATE cashflow.instrument SET sayad_registered_at = '2026-11-15 10:35+03:30', sayad_registered_by = 'treasurer' WHERE id = %s", (iid,))
        at = c.execute("SELECT sayad_registered_at AT TIME ZONE 'UTC' FROM cashflow.instrument WHERE id = %s", (iid,)).fetchone()[0]
        assert (at.hour, at.minute) == (7, 5)
        # The moment and the user go together: neither is kept without the other.
        for half in ("sayad_registered_at = NULL", "sayad_registered_by = NULL"):
            with pytest.raises(psycopg.errors.CheckViolation):
                with c.transaction():
                    c.execute(f"UPDATE cashflow.instrument SET {half} WHERE id = %s", (iid,))
        c.execute("UPDATE cashflow.instrument SET sayad_registered_at = NULL, sayad_registered_by = NULL WHERE id = %s", (iid,))
        # A received cheque is registered with its step and state (033), never ticked by a script.
        received = insert_instrument(c, 1405, state="SayadRegistered")
        assert c.execute("SELECT sayad_registered_at FROM cashflow.instrument WHERE id = %s", (received,)).fetchone() == (None,)
        c.rollback()


def test_scans_of_a_legal_action_are_kept_with_the_cheque(db):
    # 034_cashflow_legal_action_files.sql (owner, 18 Nov 2026: the screen «اقدام حقوقی» keeps the scans of the action's papers).
    add = """INSERT INTO cashflow.instrument_file (fiscal_year, file_id, instrument_id, step, file_name, content_type, size, uploaded_by, uploaded_at, content)
             VALUES (%s, %s, %s, 4, 'a.pdf', %s, %s, 'treasurer', now(), %s)"""
    with psycopg.connect(db) as c:
        c.execute("SET ROLE cashflow_svc")
        iid, fid = uuid.uuid4(), uuid.uuid4()
        c.execute(add, (1405, fid, iid, "application/pdf", 4, b"%PDF"))
        assert c.execute("SELECT tableoid::regclass::text FROM cashflow.instrument_file WHERE file_id = %s", (fid,)).fetchone()[0] == "cashflow.instrument_file_fy1405"
        for row in ((1405, uuid.uuid4(), iid, "text/html", 4, b"%PDF"),       # only PDF, JPEG or PNG
                    (1405, uuid.uuid4(), iid, "application/pdf", 5, b"%PDF"),  # the size is the content's size
                    (1405, uuid.uuid4(), iid, "application/pdf", 0, b"")):
            with pytest.raises(psycopg.errors.CheckViolation):
                with c.transaction():
                    c.execute(add, row)
        with pytest.raises(psycopg.errors.InsufficientPrivilege):  # a scan is added or removed, never changed
            with c.transaction():
                c.execute("UPDATE cashflow.instrument_file SET file_name = 'b.pdf'")
        c.execute("DELETE FROM cashflow.instrument_file WHERE file_id = %s", (fid,))
        c.execute(add, (1404, uuid.uuid4(), iid, "application/pdf", 4, b"%PDF"))
        c.commit()

    with psycopg.connect(db, autocommit=True) as c:
        c.execute("SELECT cashflow.close_fiscal_year(1404)")
    try:
        with psycopg.connect(db) as c:
            c.execute("SET ROLE cashflow_svc")
            with pytest.raises(psycopg.errors.RaiseException):  # a closed year takes no new scan
                c.execute(add, (1404, uuid.uuid4(), uuid.uuid4(), "application/pdf", 4, b"%PDF"))
    finally:
        with psycopg.connect(db, autocommit=True) as c:
            c.execute("UPDATE cashflow.fiscal_period SET status = 'Open' WHERE fiscal_year = 1404")
            for t in ("cashflow.instrument_event_fy1404", "cashflow.receipt_fy1404", "cashflow.voucher_fy1404", "cashflow.instrument_file_fy1404", "cashflow.bank_transfer_fy1404",
                      "requests.payment_request_fy1404", "requests.request_file_fy1404"):
                c.execute(f"DROP TRIGGER IF EXISTS closed_year_guard ON {t}")
            c.execute("DELETE FROM cashflow.instrument_file WHERE fiscal_year = 1404")


def test_the_voucher_template_has_the_account_of_cheques_in_legal_action(db):
    # 035_cashflow_legal_action_voucher.sql (owner's answer to Q38, 18 Nov 2026: «اسناد واخواست شده حقوقی شده»).
    with psycopg.connect(db) as c:
        c.execute("SET ROLE cashflow_svc")
        c.execute("INSERT INTO cashflow.voucher_account (account_key, ledger_account_code) VALUES ('ProtestedChequesInLegal', '1204') ON CONFLICT DO NOTHING")
        # Guarantee cheques and notes in legal action (answer to Q42): «اسناد تضمینی حقوقی شده به نفع شرکت».
        c.execute("INSERT INTO cashflow.voucher_account (account_key, ledger_account_code) VALUES ('GuaranteeChequesInLegal', '9102') ON CONFLICT DO NOTHING")
        with pytest.raises(psycopg.errors.CheckViolation):
            with c.transaction():
                c.execute("INSERT INTO cashflow.voucher_account (account_key, ledger_account_code) VALUES ('LegalCheques', '1')")
        c.rollback()


def test_direct_deposits_have_their_kind_and_a_sheba_for_paya_and_satna(db):
    # 036_cashflow_deposit_kinds.sql (owner, 18 Nov 2026: the kinds of a direct deposit into a bank account).
    add = """INSERT INTO cashflow.receipt (fiscal_year, id, kind, number, receipt_date, payer_id, payer_name, payer_detail_code, purpose_group_id, purpose_group_name,
                 purpose, recorded_by, account_kind, account_id, deposit_method, amount, currency, total_rial, state, payer_sheba)
             VALUES (1405, %s, 'BankDeposit', %s, '2026-11-18', %s, 'payer', '200015', %s, 'sales', 'sales', 'clerk', 'BankAccount', %s, %s, 1000, 'IRR', 1000, 'Recorded', %s)"""
    row = lambda n, method, sheba: (uuid.uuid4(), n, uuid.uuid4(), uuid.uuid4(), uuid.uuid4(), method, sheba)
    with psycopg.connect(db) as c:
        c.execute("SET ROLE cashflow_svc")
        for n, (method, sheba) in enumerate([("Paya", "IR062960000000100324200001"), ("Satna", "IR062960000000100324200001"), ("InternalTransfer", None),
                                             ("PaymentGateway", None), ("CardToCard", None), ("DepositSlip", None), ("Transfer", None), ("Pos", None)]):
            c.execute(add, row(9000 + n, method, sheba))
        for method, sheba in (("Paya", None),                                  # a Paya transfer needs its Sheba
                              ("DepositSlip", "IR062960000000100324200001"),   # other kinds carry none
                              ("Satna", "IR06-2960"),                          # IR and 24 digits
                              ("Cheque", None)):                               # an unknown kind
            with pytest.raises(psycopg.errors.CheckViolation):
                with c.transaction():
                    c.execute(add, row(9100, method, sheba))
        c.rollback()


def test_the_company_profile_is_one_row_with_a_small_logo(db):
    # 037_reference_company_profile.sql (owner, 18 Nov 2026: «مشخصات شرکت»; the city and postal code are the legal address's).
    with psycopg.connect(db) as c:
        c.execute("SET ROLE reference_svc")
        c.execute("INSERT INTO reference.company_profile (name, legal_address, city_id, postal_code) VALUES ('sample', 'legal', %s, '1234567890')", (uuid.uuid4(),))
        with pytest.raises(psycopg.errors.UniqueViolation):   # one profile per client database
            with c.transaction():
                c.execute("INSERT INTO reference.company_profile (name, city_id) VALUES ('second', %s)", (uuid.uuid4(),))
        for name, postal in ((" ", None), ("sample", "123")):
            with pytest.raises(psycopg.errors.CheckViolation):
                with c.transaction():
                    c.execute("UPDATE reference.company_profile SET name = %s, postal_code = %s", (name, postal))
        # 038_reference_company_details_and_logo.sql (owner, 16 Nov 2026): the logo is a PNG/JPEG of at most 1 MB, kept apart.
        with pytest.raises(psycopg.errors.CheckViolation):
            with c.transaction():
                c.execute("UPDATE reference.company_profile SET logo_type = 'application/pdf'")
        c.execute("UPDATE reference.company_profile SET logo_type = 'image/png'")
        c.execute("INSERT INTO reference.company_profile_logo (data) VALUES (%s)", (b"\x89PNG",))
        with pytest.raises(psycopg.errors.UniqueViolation):   # one logo, like the one profile
            with c.transaction():
                c.execute("INSERT INTO reference.company_profile_logo (data) VALUES (%s)", (b"\x89PNG",))
        with pytest.raises(psycopg.errors.CheckViolation):
            with c.transaction():
                c.execute("UPDATE reference.company_profile_logo SET data = %s", (b"x" * (1024 * 1024 + 1),))
        # Optional official details, each with its shape.
        c.execute(
            "UPDATE reference.company_profile SET national_id = '10101010103', economic_code = '411111111111', registration_number = '12345', "
            "phone = '+98-21-88880000', website = 'www.example.ir', email = 'info@example.ir'")
        for column, bad in (("national_id", "1234567890"), ("economic_code", "4111"), ("registration_number", "12/3"), ("phone", "abc"),
                            ("website", ""), ("email", "info")):
            with pytest.raises(psycopg.errors.CheckViolation):
                with c.transaction():
                    c.execute(f"UPDATE reference.company_profile SET {column} = %s", (bad,))
        with pytest.raises(psycopg.errors.InsufficientPrivilege):
            with c.transaction():
                c.execute("DELETE FROM reference.company_profile")  # the profile is corrected, never deleted
        c.execute("DELETE FROM reference.company_profile_logo")
        c.execute("RESET ROLE")
        c.execute("SET ROLE cashflow_svc")
        for table in ("company_profile", "company_profile_logo"):
            with pytest.raises(psycopg.errors.InsufficientPrivilege):  # another service asks reference-svc, it does not read the tables
                with c.transaction():
                    c.execute(f"SELECT * FROM reference.{table}")
        c.rollback()


def test_a_payment_request_keeps_its_payments(db):
    # 032_requests_payments.sql (owner's answer to Q36: an endorsed cheque pays an approved payment request).
    with psycopg.connect(db) as c:
        row = c.execute("""SELECT column_default, is_nullable FROM information_schema.columns
                           WHERE table_schema = 'requests' AND table_name = 'payment_request' AND column_name = 'payments'""").fetchone()
        assert row is not None and row[1] == "NO" and "[]" in row[0]


def test_a_note_receipt_has_its_own_numbers_names_its_notes_and_keeps_its_terms(db):
    # 039_cashflow_note_receipts.sql (owner's report no. 4, item 13, and his form «فرم دریافت سفته» of 16 Nov 2026).
    add = """INSERT INTO cashflow.receipt (fiscal_year, id, kind, number, receipt_date, payer_id, payer_name, payer_detail_code,
                 purpose_group_id, purpose_group_name, purpose, recorded_by, instrument_ids, total_rial, state, note_terms)
             VALUES (1405, %s, %s, %s, '2026-11-16', %s, 'الف', '200015', %s, 'تضمین', 'تضمین قرارداد', 'test', %s, 1000, 'Recorded', %s)"""
    terms = '{"reason": "Guarantee", "form": "Paper", "maturity": "OnDemand"}'
    with psycopg.connect(db) as c:
        c.execute("SET ROLE cashflow_svc")
        rid = uuid.uuid4()
        c.execute(add, (rid, "Notes", 1, uuid.uuid4(), uuid.uuid4(), [uuid.uuid4()], terms))
        assert c.execute("SELECT note_terms->>'maturity' FROM cashflow.receipt WHERE id = %s", (rid,)).fetchone()[0] == "OnDemand"
        for kind, number, notes, note_terms in (
                ("Notes", 2, [], terms),                        # a note receipt names its notes
                ("Notes", 2, [uuid.uuid4()], None),             # and always has its terms
                ("Instruments", 90, [uuid.uuid4()], terms),     # which no other kind has
                ("Bills", 1, [uuid.uuid4()], None)):
            with pytest.raises(psycopg.errors.CheckViolation):
                with c.transaction():
                    c.execute(add, (uuid.uuid4(), kind, number, uuid.uuid4(), uuid.uuid4(), notes, note_terms))
        c.execute("""INSERT INTO cashflow.receipt_number (fiscal_year, kind, last_number) VALUES (1405, 'Notes', 1)
                     ON CONFLICT (fiscal_year, kind) DO UPDATE SET last_number = cashflow.receipt_number.last_number + 1""")
        c.execute("INSERT INTO cashflow.voucher_account (account_key, ledger_account_code) VALUES ('GuaranteeNotesForCompany', '9102') ON CONFLICT DO NOTHING")
        # 041_cashflow_note_steps.sql (owner, 16 Nov 2026: steps of a note after receipt): «سفته های در جریان وصول».
        c.execute("INSERT INTO cashflow.voucher_account (account_key, ledger_account_code) VALUES ('NotesInCollection', '1204') ON CONFLICT DO NOTHING")
        with pytest.raises(psycopg.errors.CheckViolation):
            with c.transaction():
                c.execute("INSERT INTO cashflow.voucher_account (account_key, ledger_account_code) VALUES ('NotesProtested', '1205')")
        c.rollback()


def test_signatories_are_unique_and_say_what_they_sign_and_the_signature_rule_is_gone(db):
    # 040_reference_signatories.sql (owner, 16 Nov 2026) and 048 (his report no. 8, 21 Nov 2026): position from a list, extension,
    # e-mail, cheque and note ticks, scan of the signature beside the row; the rule per kind of document is removed.
    add = """INSERT INTO reference.signatory (id, full_name, name_key, position, national_code, mobile) VALUES (%s, %s, %s, 'مدیر عامل', %s, %s)"""
    with psycopg.connect(db) as c:
        c.execute("SET ROLE reference_svc")
        ceo, cfo = uuid.uuid4(), uuid.uuid4()
        c.execute(add, (ceo, "علی رضایی", "علیرضایی", "0123456789", "09121234567"))
        c.execute(add, (cfo, "بهرام کریمی", "بهرامکریمی", None, None))
        for row, error in (
                ((uuid.uuid4(), "علی رضایی", "علیرضایی", None, None), psycopg.errors.UniqueViolation),       # the same name
                ((uuid.uuid4(), "دیگری", "دیگری", "0123456789", None), psycopg.errors.UniqueViolation),       # the same national code
                ((uuid.uuid4(), "دیگری", "دیگری", "12345", None), psycopg.errors.CheckViolation),
                ((uuid.uuid4(), "دیگری", "دیگری", None, "02188990011"), psycopg.errors.CheckViolation)):
            with pytest.raises(error):
                with c.transaction():
                    c.execute(add, row)
        # A row written the old way signs cheques and notes, with its position under «سایر», no scan and not in use; the third tick
        # («قراردادها و سایر اسناد تعهدی», owner's answer to Q88) is off unless written.
        assert c.execute("SELECT position_kind, signs_cheques, signs_notes, signs_contracts, signature_type, in_use FROM reference.signatory WHERE id = %s", (ceo,)).fetchone() \
            == ("Other", True, True, False, None, False)
        for change, error in (
                ("position_kind = 'Treasurer'", psycopg.errors.CheckViolation),                     # not a position of the list
                ("signs_cheques = false, signs_notes = false", psycopg.errors.CheckViolation),      # signs nothing
                ("extension = '21-4'", psycopg.errors.CheckViolation),
                ("signature_type = 'application/pdf'", psycopg.errors.CheckViolation)):
            with pytest.raises(error):
                with c.transaction():
                    c.execute(f"UPDATE reference.signatory SET {change} WHERE id = %s", (ceo,))
        c.execute("UPDATE reference.signatory SET signs_cheques = false, signs_notes = false, signs_contracts = true WHERE id = %s", (cfo,))  # contracts alone
        c.execute("UPDATE reference.signatory SET position_kind = 'ManagingDirector', extension = '214', email = 'ceo@nazho.example', signs_notes = false, "
                  "signature_type = 'image/png' WHERE id = %s", (ceo,))
        c.execute("INSERT INTO reference.signatory_signature (signatory_id, data) VALUES (%s, %s)", (ceo, b"\x89PNG"))
        with pytest.raises(psycopg.errors.UniqueViolation):                                           # one scan per signatory
            with c.transaction():
                c.execute("INSERT INTO reference.signatory_signature (signatory_id, data) VALUES (%s, %s)", (ceo, b"\x89PNG"))
        with pytest.raises(psycopg.errors.CheckViolation):                                            # at most 1 MB
            with c.transaction():
                c.execute("INSERT INTO reference.signatory_signature (signatory_id, data) VALUES (%s, %s)", (cfo, b"0" * (1024 * 1024 + 1)))
        c.execute("DELETE FROM reference.signatory WHERE id = %s", (ceo,))                           # the scan goes with its signatory
        assert c.execute("SELECT count(*) FROM reference.signatory_signature WHERE signatory_id = %s", (ceo,)).fetchone()[0] == 0
        assert c.execute("SELECT to_regclass('reference.signature_rule')").fetchone()[0] is None      # «قاعده امضاء اسناد بهادار» removed
        c.execute("SET ROLE cashflow_svc")
        with pytest.raises(psycopg.errors.InsufficientPrivilege):  # another service does not read reference-svc's tables
            with c.transaction():
                c.execute("SELECT 1 FROM reference.signatory")
        c.rollback()


def test_a_permission_holder_has_roles_each_with_its_operations(db):
    # 051_reference_signatories_and_permission_holders.sql (owner's report no. 8): «دارندگان مجوزها (فرم‌ها)».
    add = "INSERT INTO reference.permission_holder (id, full_name, name_key, job_title, national_code, extension) VALUES (%s, %s, %s, %s, %s, %s)"
    role = "INSERT INTO reference.permission_holder_role (holder_id, role, title, operations, place) VALUES (%s, %s, %s, %s, %s)"
    with psycopg.connect(db) as c:
        c.execute("SET ROLE reference_svc")
        cfo = uuid.uuid4()
        c.execute(add, (cfo, "بهرام کریمی", "بهرامکریمی", "مدیر مالی", "0123456789", "120"))
        for row, error in (
                ((uuid.uuid4(), "بهرام کریمی", "بهرامکریمی", "مدیر", None, None), psycopg.errors.UniqueViolation),   # the same name
                ((uuid.uuid4(), "دیگری", "دیگری", "مدیر", "0123456789", None), psycopg.errors.UniqueViolation),       # the same national code
                ((uuid.uuid4(), "دیگری", "دیگری", " ", None, None), psycopg.errors.CheckViolation),                   # no job title
                ((uuid.uuid4(), "دیگری", "دیگری", "مدیر", None, "12a"), psycopg.errors.CheckViolation)):
            with pytest.raises(error):
                with c.transaction():
                    c.execute(add, row)
        c.execute(role, (cfo, "FirstApprover", "تصویب کننده (اول)", ["PaymentRequest", "ChequePayment"], None))
        # Owner, 22 Nov 2026: a role under «سایر» has its place among the fixed steps of the approval flow; a fixed role has none.
        c.execute(role, (cfo, "Other", "ناظر", ["PettyCash"], "AfterSecondConfirmer"))
        for row, error in (
                ((cfo, "FirstApprover", "تصویب کننده (اول)", ["CashReceipt"], None), psycopg.errors.UniqueViolation),  # a role is ticked once
                ((cfo, "Treasurer", "خزانه دار", ["CashReceipt"], None), psycopg.errors.CheckViolation),              # not a role of the form
                ((cfo, "SecondApprover", "تصویب کننده (دوم)", [], None), psycopg.errors.CheckViolation),               # a role without an operation
                ((cfo, "SecondApprover", "تصویب کننده (دوم)", ["CashReceipt"], "AfterFirstApprover"), psycopg.errors.CheckViolation),  # a fixed role has no place
                ((cfo, "SecondConfirmer", "تایید کننده (دوم)", ["CashReceipt"], "Middle"), psycopg.errors.CheckViolation),            # not a place
                ((uuid.uuid4(), "FirstConfirmer", "تایید کننده (اول)", ["CashReceipt"], None), psycopg.errors.ForeignKeyViolation)):
            with pytest.raises(error):
                with c.transaction():
                    c.execute(role, row)
        with pytest.raises(psycopg.errors.CheckViolation):                                            # «سایر» always has a place
            with c.transaction():
                c.execute("UPDATE reference.permission_holder_role SET place = NULL WHERE holder_id = %s AND role = 'Other'", (cfo,))
        c.execute("UPDATE reference.permission_holder SET signature_type = 'image/jpeg' WHERE id = %s", (cfo,))
        c.execute("INSERT INTO reference.permission_holder_signature (holder_id, data) VALUES (%s, %s)", (cfo, b"\xff\xd8\xff"))
        c.execute("DELETE FROM reference.permission_holder WHERE id = %s", (cfo,))                    # roles and scan go with the holder
        assert c.execute("SELECT count(*) FROM reference.permission_holder_role WHERE holder_id = %s", (cfo,)).fetchone()[0] == 0
        assert c.execute("SELECT count(*) FROM reference.permission_holder_signature WHERE holder_id = %s", (cfo,)).fetchone()[0] == 0
        c.execute("SET ROLE requests_svc")
        with pytest.raises(psycopg.errors.InsufficientPrivilege):  # other services ask reference-svc's API (ADR 0001)
            with c.transaction():
                c.execute("SELECT 1 FROM reference.permission_holder")
        c.rollback()


def test_a_bank_account_keeps_its_number_of_signatures_and_its_signatories(db):
    # 052_accounts_bank_account_signatories.sql (owner's report no. 8): the authorised signatories of each bank account.
    with psycopg.connect(db) as c:
        c.execute("SET ROLE accounts_svc")
        account = uuid.uuid4()
        c.execute("INSERT INTO accounts.bank_account (id, account_number, number_key, bank_id, currency, ledger_account, is_facility, is_active) "
                  "VALUES (%s, %s, %s, %s, 'IRR', '1103', false, true)", (account, "0303-8-1", "030381", uuid.uuid4()))
        assert c.execute("SELECT required_signatures FROM accounts.bank_account WHERE id = %s", (account,)).fetchone()[0] == 0
        with pytest.raises(psycopg.errors.CheckViolation):                                            # one digit
            with c.transaction():
                c.execute("UPDATE accounts.bank_account SET required_signatures = 10 WHERE id = %s", (account,))
        c.execute("UPDATE accounts.bank_account SET required_signatures = 2 WHERE id = %s", (account,))
        add = "INSERT INTO accounts.bank_account_signatory (bank_account_id, signatory_id, kind, position) VALUES (%s, %s, %s, %s)"
        ceo = uuid.uuid4()
        c.execute(add, (account, ceo, "Fixed", 0))
        c.execute(add, (account, uuid.uuid4(), "Variable", 1))
        for row, error in (
                ((account, ceo, "Variable", 2), psycopg.errors.UniqueViolation),                      # a signatory once per account
                ((account, uuid.uuid4(), "Sometimes", 2), psycopg.errors.CheckViolation),             # fixed or variable
                ((uuid.uuid4(), ceo, "Fixed", 0), psycopg.errors.ForeignKeyViolation)):
            with pytest.raises(error):
                with c.transaction():
                    c.execute(add, row)
        c.execute("DELETE FROM accounts.bank_account WHERE id = %s", (account,))                     # the signatories go with the account
        assert c.execute("SELECT count(*) FROM accounts.bank_account_signatory WHERE bank_account_id = %s", (account,)).fetchone()[0] == 0
        c.execute("SET ROLE cashflow_svc")
        with pytest.raises(psycopg.errors.InsufficientPrivilege):
            with c.transaction():
                c.execute("SELECT 1 FROM accounts.bank_account_signatory")
        c.rollback()




def test_beneficiaries_obligors_and_guarantors_share_a_table_with_groups_mobile_and_area_code(db):
    # 043_reference_parties.sql (owner, 19 Nov 2026: «ذینفعان / متعهدین / ضامنین» on one form, mobile number, area code in its own box).
    with psycopg.connect(db) as c:
        c.execute("SET ROLE reference_svc")
        old = uuid.uuid4()
        c.execute("INSERT INTO reference.beneficiary (id, detail_code, legal_name) VALUES (%s, '883001', 'ذینفع قدیمی')", (old,))
        # An entry saved without the new columns is a beneficiary.
        assert c.execute("SELECT is_beneficiary, is_obligor, is_guarantor, mobile, phone_area_code FROM reference.beneficiary WHERE id = %s",
                         (old,)).fetchone() == (True, False, False, None, None)
        add = """INSERT INTO reference.beneficiary (id, detail_code, legal_name, is_beneficiary, is_obligor, is_guarantor, mobile, phone_area_code)
                 VALUES (%s, %s, 'ضامن', %s, %s, %s, %s, %s)"""
        c.execute(add, (uuid.uuid4(), "883002", False, True, True, "09121234567", "021"))
        for detail, groups, mobile, area in [
            ("883003", (False, False, False), None, None),          # in no group
            ("883004", (True, False, False), "9121234567", None),   # a mobile number is 09 and nine digits
            ("883005", (True, False, False), None, "21"),           # an area code starts with 0
            ("883006", (True, False, False), None, "02155"),        # and has at most 4 digits
        ]:
            with pytest.raises(psycopg.errors.CheckViolation):
                with c.transaction():
                    c.execute(add, (uuid.uuid4(), detail, *groups, mobile, area))
        c.rollback()


def test_a_cheque_transfer_request_names_its_cheque_and_the_scripts_run_again_over_it(db):
    # 044_requests_cheque_transfer.sql (owner, 19 Nov 2026: payment method «ثبت انتقال (خرج چک)»).
    add = """INSERT INTO requests.payment_request (fiscal_year, id, number, request_date, requester_id, requester_name, beneficiary_id,
                 beneficiary_detail_code, beneficiary_name, purpose_group_id, purpose_group_name, purpose, amount, currency, method, priority,
                 state, recorded_by, cheque_id, cheque_number, cheque_due_date, cheque_payer, pay_from_kind, pay_from_id)
             VALUES (1405, %s, %s, '2026-11-19', %s, 'الف', %s, '300200', 'ب', %s, 'خرید', 'بابت بدهی', 1000, 'IRR', %s, 1, 'Registered', 'test',
                     %s, %s, %s, %s, %s, %s)"""
    ids = [uuid.uuid4() for _ in range(5)]
    cheque = uuid.uuid4()

    def request(c, i, number, method, cheque_id=None, number_on_cheque=None, payer=None, pay_from=None):
        c.execute(add, (ids[i], number, uuid.uuid4(), uuid.uuid4(), uuid.uuid4(), method, cheque_id, number_on_cheque,
                        date(2026, 12, 20) if cheque_id else None, payer, "BankAccount" if pay_from else None, pay_from))

    with psycopg.connect(db) as c:
        c.execute("SET ROLE requests_svc")
        request(c, 0, 9001, "ChequeTransfer", cheque, "445566", "فروشگاه آفتاب")
        for bad in (
            lambda: request(c, 1, 9002, "ChequeTransfer"),                                               # the method names its cheque
            lambda: request(c, 2, 9003, "Cash", cheque, "445566", "فروشگاه آفتاب"),                       # a cheque only with that method
            lambda: request(c, 3, 9004, "ChequeTransfer", cheque, None, "فروشگاه آفتاب"),                 # with its number
            lambda: request(c, 4, 9005, "ChequeTransfer", cheque, "445566", "فروشگاه آفتاب", uuid.uuid4()),  # and no account paid from
        ):
            with pytest.raises(psycopg.errors.CheckViolation):
                with c.transaction():
                    bad()
        c.commit()

    # Every start re-runs every script: 041 rewrites the list of methods and must keep the row saved with the newest one.
    params = psycopg.conninfo.conninfo_to_dict(db)
    env = dict(os.environ, PGHOST=params.get("host", ""), PGPORT=str(params.get("port", "5432")), PGUSER=params.get("user", "postgres"))
    try:
        result = subprocess.run([str(HERE / "apply.sh"), params["dbname"]], env=env, capture_output=True, text=True)
        assert result.returncode == 0, result.stderr[-2000:]
    finally:
        with psycopg.connect(db, autocommit=True) as c:
            c.execute("DELETE FROM requests.payment_request WHERE id = ANY(%s)", (ids,))


def test_payment_sheets_are_numbered_from_one_each_fiscal_year(db):
    # 045_cashflow_payment_sheets.sql (owner's answer to Q57, 19 Nov 2026: «برگ پرداخت» has a serial number of its own).
    take = """INSERT INTO cashflow.payment_sheet_number (fiscal_year, last_number) VALUES (%s, 1)
              ON CONFLICT (fiscal_year) DO UPDATE SET last_number = cashflow.payment_sheet_number.last_number + 1 RETURNING last_number"""
    with psycopg.connect(db) as c:
        c.execute("SET ROLE cashflow_svc")
        assert [c.execute(take, (y,)).fetchone()[0] for y in (1405, 1405, 1406, 1405)] == [1, 2, 1, 3]
        with pytest.raises(psycopg.errors.CheckViolation):
            with c.transaction():
                c.execute("UPDATE cashflow.payment_sheet_number SET last_number = -1 WHERE fiscal_year = 1405")
        c.execute("RESET ROLE")
        c.execute("SET ROLE requests_svc")
        with pytest.raises(psycopg.errors.InsufficientPrivilege):  # another service does not number the sheets
            with c.transaction():
                c.execute("SELECT last_number FROM cashflow.payment_sheet_number")
        c.rollback()


def test_the_cashflow_service_may_delete_a_cheque_taken_off_a_corrected_receipt(db):
    # 046_cashflow_receipt_corrections.sql: report no. 6, items 2 and 6. The step first (it points at the cheque), then the cheque.
    with psycopg.connect(db) as c:
        iid = insert_instrument(c, 1405)
        insert_event(c, 1405, 1405, iid)
        c.execute("SET ROLE cashflow_svc")
        with pytest.raises(psycopg.errors.ForeignKeyViolation):
            with c.transaction():
                c.execute("DELETE FROM cashflow.instrument WHERE id = %s", (iid,))
        c.execute("DELETE FROM cashflow.instrument_event WHERE instrument_id = %s", (iid,))
        c.execute("DELETE FROM cashflow.instrument WHERE id = %s", (iid,))
        assert c.execute("SELECT count(*) FROM cashflow.instrument WHERE id = %s", (iid,)).fetchone()[0] == 0


def test_a_deleted_receipt_keeps_its_row_with_who_deleted_it_and_when(db):
    # 046_cashflow_receipt_corrections.sql: the owner's answers to Q59 and Q67 (19 and 20 Nov 2026). The row stays, in the state 'Deleted'.
    with psycopg.connect(db) as c:
        c.execute("SET ROLE cashflow_svc")
        rid = uuid.uuid4()
        c.execute(
            """INSERT INTO cashflow.receipt (fiscal_year, id, kind, number, receipt_date, payer_id, payer_name, payer_detail_code, purpose_group_id,
                   purpose_group_name, purpose, recorded_by, account_kind, account_id, amount, currency, total_rial, state)
               VALUES (1405, %s, 'Cash', 990001, '2026-11-14', %s, 'الف', '200015', %s, 'فروش', 'فروش', 'test', 'CashDesk', %s, 1000, 'IRR', 1000, 'Recorded')""",
            (rid, uuid.uuid4(), uuid.uuid4(), uuid.uuid4()))
        with pytest.raises(psycopg.errors.CheckViolation):   # deleted without who and when
            with c.transaction():
                c.execute("UPDATE cashflow.receipt SET state = 'Deleted' WHERE id = %s", (rid,))
        with pytest.raises(psycopg.errors.CheckViolation):   # a mark of deletion on a receipt that is not deleted
            with c.transaction():
                c.execute("UPDATE cashflow.receipt SET deleted_at = now(), deleted_by = 'x' WHERE id = %s", (rid,))
        c.execute("UPDATE cashflow.receipt SET state = 'Deleted', deleted_by = 'clerk-1', deleted_at = now() WHERE id = %s", (rid,))
        with pytest.raises(psycopg.errors.CheckViolation):
            with c.transaction():
                c.execute("UPDATE cashflow.receipt SET state = 'Gone' WHERE id = %s", (rid,))
        with pytest.raises(psycopg.errors.InsufficientPrivilege):   # the service never deletes a receipt row
            with c.transaction():
                c.execute("DELETE FROM cashflow.receipt WHERE id = %s", (rid,))
        # A cancelled receipt still needs its date and reason.
        with pytest.raises(psycopg.errors.CheckViolation):
            with c.transaction():
                c.execute("UPDATE cashflow.receipt SET state = 'Cancelled', deleted_by = NULL, deleted_at = NULL WHERE id = %s", (rid,))


def test_a_company_card_without_a_bank_account_is_entered_once(db):
    # 047_accounts_company_cards.sql: the owner's report no. 6, item 12, and his answer to Q69 (20 Nov 2026).
    add = """INSERT INTO accounts.company_card (id, card_number, holder_name, bank_id, ledger_account, detail1)
             VALUES (%s, %s, 'شرکت نمونه', %s, '1105', %s)"""
    with psycopg.connect(db) as c:
        c.execute("SET ROLE accounts_svc")
        c.execute(add, (uuid.uuid4(), "6037991234567893", uuid.uuid4(), "600009"))
        c.execute(add, (uuid.uuid4(), "6219861034529007", uuid.uuid4(), None))   # an account that takes no تفصیل
        with pytest.raises(psycopg.errors.UniqueViolation):
            with c.transaction():
                c.execute(add, (uuid.uuid4(), "6037991234567893", uuid.uuid4(), None))
        with pytest.raises(psycopg.errors.CheckViolation):   # 16 digits
            with c.transaction():
                c.execute(add, (uuid.uuid4(), "6037-9912-3456", uuid.uuid4(), None))
        with pytest.raises(psycopg.errors.InsufficientPrivilege):   # a card is switched off, never deleted
            with c.transaction():
                c.execute("DELETE FROM accounts.company_card")
        c.rollback()
        c.execute("SET ROLE cashflow_svc")
        with pytest.raises(psycopg.errors.InsufficientPrivilege):   # another service asks accounts-svc, it does not read its table
            c.execute("SELECT count(*) FROM accounts.company_card")


def test_a_deposit_onto_a_bank_card_has_its_own_numbers_its_card_and_its_kinds_of_deposit(db):
    # 048_cashflow_card_deposits.sql and the lists of 033: «واریز به کارت بانک» (owner's report no. 6, item 12; answers to Q68–Q70).
    add = """INSERT INTO cashflow.receipt (fiscal_year, id, kind, number, receipt_date, payer_id, payer_name, payer_detail_code, purpose_group_id, purpose_group_name,
                 purpose, recorded_by, account_kind, account_id, deposit_method, amount, currency, total_rial, state)
             VALUES (1405, %s, %s, %s, '2026-11-20', %s, 'payer', '200015', %s, 'sales', 'sales', 'clerk', %s, %s, %s, 1000, 'IRR', 1000, 'Recorded')"""
    row = lambda kind, n, account, method: (uuid.uuid4(), kind, n, uuid.uuid4(), uuid.uuid4(), account, uuid.uuid4(), method)
    with psycopg.connect(db) as c:
        c.execute("SET ROLE cashflow_svc")
        # A petty-cash holder's card or a company card; card to card, a deposit slip or the company's gateway (answer to Q70).
        for n, (account, method) in enumerate([("PettyCashCard", "CardToCard"), ("CompanyCard", "DepositSlip"), ("CompanyCard", "PaymentGateway")]):
            c.execute(add, row("CardDeposit", 9500 + n, account, method))
        # Its own series: a bank deposit may have the same number in the same year (answer to Q19 for every kind).
        c.execute(add, row("BankDeposit", 9500, "BankAccount", "CardToCard"))
        with pytest.raises(psycopg.errors.UniqueViolation):
            with c.transaction():
                c.execute(add, row("CardDeposit", 9500, "CompanyCard", "CardToCard"))
        for account, method in (("BankAccount", "CardToCard"),      # a card deposit goes onto a card
                                ("CashDesk", "CardToCard"),
                                ("PettyCashCard", "Paya"),          # not a kind of deposit onto a card
                                ("CompanyCard", None),
                                ("Wallet", "CardToCard")):          # an unknown kind of account
            with pytest.raises(psycopg.errors.CheckViolation):
                with c.transaction():
                    c.execute(add, row("CardDeposit", 9600, account, method))
        with pytest.raises(psycopg.errors.CheckViolation):          # a bank deposit still goes into a bank account
            with c.transaction():
                c.execute(add, row("BankDeposit", 9601, "CompanyCard", "CardToCard"))
        c.execute("INSERT INTO cashflow.receipt_number (fiscal_year, kind, last_number) VALUES (1405, 'CardDeposit', 3) ON CONFLICT DO NOTHING")
        c.rollback()


def test_transfers_between_the_companys_accounts_have_their_numbers_ways_and_limits(db):
    # 049_cashflow_bank_transfers.sql (owner's report no. 7, 20 Nov 2026: «نقل و انتقال بین بانکی»).
    add = """INSERT INTO cashflow.bank_transfer (fiscal_year, id, number, transfer_date, method, channel, source_account_id, source_account_number, source_bank_id,
                 source_bank_name, destination_account_id, destination_account_number, destination_bank_id, destination_bank_name, amount, currency, amount_rial,
                 cheque, state, recorded_by)
             VALUES (%(year)s, %(id)s, %(number)s, %(day)s, %(method)s, %(channel)s, %(source)s, '0101-1', %(source_bank)s, 'ملت', %(destination)s, '0202-1',
                     %(destination_bank)s, 'ملی', 1000, %(currency)s, 1000, %(cheque)s, %(state)s, 'clerk')"""
    mellat, melli, source = uuid.uuid4(), uuid.uuid4(), uuid.uuid4()
    cheque = '{"issuedChequeId": "%s", "sheet": 100500, "number": "100500", "sayadId": "4821123456780007", "dueDate": "2027-01-05"}' % uuid.uuid4()

    def row(number, method="Paya", channel="Remote", state="Recorded", same_bank=False, cheque=None, year=1405, day=date(2026, 11, 20), currency="IRR", destination=None):
        return dict(year=year, id=uuid.uuid4(), number=number, day=day, method=method, channel=channel, source=source, source_bank=mellat,
                    destination=destination or uuid.uuid4(), destination_bank=mellat if same_bank else melli, currency=currency, cheque=cheque, state=state)

    with psycopg.connect(db) as c:
        names = {r[0] for r in c.execute("SELECT relname FROM pg_class WHERE relname LIKE 'bank_transfer_fy14%'")}
        assert {"bank_transfer_fy1404", "bank_transfer_fy1405"} <= names
        c.execute("SET ROLE cashflow_svc")
        c.execute(add, row(9001))
        c.execute(add, row(9002, "Internal", "InPerson", same_bank=True))
        c.execute(add, row(9003, "Cheque", None, "ChequeIssued", cheque=cheque))
        c.execute(add, row(9004, "Cheque", None, "ChequeIssued", same_bank=True, cheque=cheque))   # a cheque may stay within one bank
        c.execute(add, row(9001, year=1404, day=date(2025, 11, 20)))                               # numbers are per fiscal year
        for bad, error in (
            (row(9001), psycopg.errors.UniqueViolation),                                       # a number once a year
            (row(9010, "Internal", "Remote"), psycopg.errors.CheckViolation),                  # internal: the same bank
            (row(9010, "Satna", "Remote", same_bank=True), psycopg.errors.CheckViolation),     # Pol, Paya, Satna: two banks
            (row(9010, "Paya", "Remote", currency="USD"), psycopg.errors.CheckViolation),      # and Rial
            (row(9010, "Paya", None), psycopg.errors.CheckViolation),                          # an electronic order names its channel
            (row(9010, "Cheque", "Remote", "ChequeIssued", cheque=cheque), psycopg.errors.CheckViolation),
            (row(9010, "Cheque", None, "ChequeIssued"), psycopg.errors.CheckViolation),        # a cheque transfer keeps its cheque
            (row(9010, "Cheque", None, "Recorded", cheque=cheque), psycopg.errors.CheckViolation),
            (row(9010, "Paya", "Remote", "Collected"), psycopg.errors.CheckViolation),
            (row(9010, "Card", "Remote"), psycopg.errors.CheckViolation),                      # an unknown way
            (row(9010, destination=source), psycopg.errors.CheckViolation),                    # two different accounts
            (row(9010, state="Deleted"), psycopg.errors.CheckViolation),                       # a deleted transfer says who and when
        ):
            with pytest.raises(error):
                with c.transaction():
                    c.execute(add, bad)
        # The owner's answers of 21 Nov 2026: a cancelled cheque transfer (Q79), the bank's fee of an electronic one (Q77), and the
        # payment request a transfer paid, with the key of that payment (Q82).
        c.execute("UPDATE cashflow.bank_transfer SET state = 'Cancelled' WHERE fiscal_year = 1405 AND number = 9003")
        c.execute("""UPDATE cashflow.bank_transfer SET fee_rial = 35000, payment_request_id = %s, payment_request_number = 12, payment_key = 'transfer:x:1'
                     WHERE fiscal_year = 1405 AND number = 9002""", (uuid.uuid4(),))
        for bad in ("UPDATE cashflow.bank_transfer SET state = 'Cancelled' WHERE fiscal_year = 1405 AND number = 9002",       # only a cheque is cancelled
                    "UPDATE cashflow.bank_transfer SET fee_rial = 0 WHERE fiscal_year = 1405 AND number = 9002",
                    "UPDATE cashflow.bank_transfer SET fee_rial = 100 WHERE fiscal_year = 1405 AND number = 9004",             # a cheque has no fee
                    "UPDATE cashflow.bank_transfer SET payment_key = NULL WHERE fiscal_year = 1405 AND number = 9002",         # request, number and key together
                    "UPDATE cashflow.bank_transfer SET state = 'Returned' WHERE fiscal_year = 1405 AND number = 9004"):
            with pytest.raises(psycopg.errors.CheckViolation):
                with c.transaction():
                    c.execute(bad)
        # Deleted by mistake: the row stays, marked; the service never removes it.
        c.execute("UPDATE cashflow.bank_transfer SET state = 'Deleted', deleted_by = 'clerk', deleted_at = now() WHERE fiscal_year = 1405 AND number = 9001")
        with pytest.raises(psycopg.errors.InsufficientPrivilege):
            with c.transaction():
                c.execute("DELETE FROM cashflow.bank_transfer WHERE number = 9001")

        take = """INSERT INTO cashflow.bank_transfer_number (fiscal_year, last_number) VALUES (%s, 1)
                  ON CONFLICT (fiscal_year) DO UPDATE SET last_number = cashflow.bank_transfer_number.last_number + 1 RETURNING last_number"""
        assert [c.execute(take, (y,)).fetchone()[0] for y in (1405, 1405, 1406, 1405)] == [1, 2, 1, 3]

        # The limits are the company's data: they start with the owner's figures and are changed, emptied and given per bank.
        limits = {r[0]: r[1:] for r in c.execute(
            """SELECT method, min_per_order, max_per_order_in_person, max_per_order_remote, max_per_day_in_person, max_per_day_remote, max_count_per_day
               FROM cashflow.transfer_limit WHERE bank_key = ''""")}
        assert limits == {"Internal": (None, None, None, None, None, None), "Pol": (None, None, None, 3_000_000_000, 2_000_000_000, 5),
                          "Paya": (None, 5_000_000_000, 3_000_000_000, None, None, 5), "Satna": (2_000_000_000, None, None, None, None, None)}
        c.execute("INSERT INTO cashflow.transfer_limit (method, bank_key, max_per_order_remote) VALUES ('Internal', %s, 500000000)", (str(mellat),))
        c.execute("DELETE FROM cashflow.transfer_limit WHERE bank_key = %s", (str(mellat),))
        for bad in ("INSERT INTO cashflow.transfer_limit (method, bank_key) VALUES ('Cheque', '')",        # no limits for cheques
                    "INSERT INTO cashflow.transfer_limit (method, bank_key) VALUES ('Pol', 'ملت')",         # a bank is named by its id
                    "UPDATE cashflow.transfer_limit SET max_count_per_day = 0 WHERE method = 'Pol'",
                    "UPDATE cashflow.transfer_limit SET min_per_order = -1 WHERE method = 'Satna'"):
            with pytest.raises(psycopg.errors.CheckViolation):
                with c.transaction():
                    c.execute(bad)

        # A sheet of a deleted cheque transfer is freed by the service (the record never happened).
        c.execute("RESET ROLE")
        book = uuid.uuid4()
        c.execute("INSERT INTO cashflow.cheque_book (id, bank_account_id, serial, first_sheet, last_sheet) VALUES (%s, %s, '1234', 100500, 100524)", (book, source))
        c.execute("SET ROLE cashflow_svc")
        c.execute("INSERT INTO cashflow.cheque_sheet (cheque_book_id, sheet, sheet_use) VALUES (%s, 100500, 'Issued')", (book,))
        assert c.execute("DELETE FROM cashflow.cheque_sheet WHERE cheque_book_id = %s AND sheet = 100500 AND sheet_use = 'Issued'", (book,)).rowcount == 1

        c.execute("RESET ROLE")
        c.execute("SET ROLE requests_svc")
        with pytest.raises(psycopg.errors.InsufficientPrivilege):  # another service does not read the transfers
            with c.transaction():
                c.execute("SELECT count(*) FROM cashflow.bank_transfer")
        c.rollback()


def test_a_transfer_has_its_vouchers_and_the_company_keeps_changed_limits_when_the_scripts_run_again(db):
    # 046: confirmed vouchers of a transfer (source 'Transfer': step 0 the payer's or the electronic one, step 1 the receiver's, step 2
    # the maturity of a post-dated cheque, steps 3 and 4 the two sides of a cancelled cheque), the closed-year guard on the transfers,
    # and the seed of the limits, which must not bring back a figure the company changed.
    add = """INSERT INTO cashflow.voucher (fiscal_year, id, source, source_id, step, operation, voucher_date, lines, total_rial, confirmed_by, confirmed_at)
             VALUES (1405, %s, 'Transfer', %s, %s, 'نقل و انتقال بانکی', '2026-11-20', '[]', 1000, 'treasurer', now())"""
    transfer = uuid.uuid4()
    with psycopg.connect(db) as c:
        c.execute("SET ROLE cashflow_svc")
        for step in range(5):
            c.execute(add, (uuid.uuid4(), transfer, step))
        for step, error in ((1, psycopg.errors.UniqueViolation), (5, psycopg.errors.CheckViolation)):
            with pytest.raises(error):
                with c.transaction():
                    c.execute(add, (uuid.uuid4(), transfer, step))
        for key in ("FundsInTransit", "BankFees", "NotesPayable"):
            c.execute("INSERT INTO cashflow.voucher_account (account_key, ledger_account_code) VALUES (%s, '1109') ON CONFLICT DO NOTHING", (key,))
        c.rollback()

    params = psycopg.conninfo.conninfo_to_dict(db)
    env = dict(os.environ, PGHOST=params.get("host", ""), PGPORT=str(params.get("port", "5432")), PGUSER=params.get("user", "postgres"))
    old = uuid.uuid4()
    with psycopg.connect(db, autocommit=True) as c:
        c.execute("UPDATE cashflow.transfer_limit SET max_per_order_remote = 7000000000, max_count_per_day = NULL WHERE method = 'Paya' AND bank_key = ''")
        c.execute("""INSERT INTO cashflow.bank_transfer (fiscal_year, id, number, transfer_date, method, channel, source_account_id, source_account_number, source_bank_id,
                         source_bank_name, destination_account_id, destination_account_number, destination_bank_id, destination_bank_name, amount, amount_rial, state, recorded_by)
                     VALUES (1404, %s, 9900, '2025-11-20', 'Paya', 'Remote', %s, 'a', %s, 'x', %s, 'b', %s, 'y', 10, 10, 'Recorded', 'clerk')""",
                  (old, uuid.uuid4(), uuid.uuid4(), uuid.uuid4(), uuid.uuid4()))
        # Rows with the newest values (a cancelled cheque transfer, a voucher of step 4, a request for a transfer between the company's
        # accounts) must not stop the scripts, which rewrite those lists at every start.
        newest, voucher, request = uuid.uuid4(), uuid.uuid4(), uuid.uuid4()
        c.execute("""INSERT INTO cashflow.bank_transfer (fiscal_year, id, number, transfer_date, method, source_account_id, source_account_number, source_bank_id,
                         source_bank_name, destination_account_id, destination_account_number, destination_bank_id, destination_bank_name, amount, amount_rial, cheque, state, recorded_by)
                     VALUES (1405, %s, 9901, '2026-11-21', 'Cheque', %s, 'a', %s, 'x', %s, 'b', %s, 'y', 10, 10, '{}', 'Cancelled', 'clerk')""",
                  (newest, uuid.uuid4(), uuid.uuid4(), uuid.uuid4(), uuid.uuid4()))
        c.execute(add, (voucher, uuid.uuid4(), 4))
        c.execute("""INSERT INTO requests.payment_request (fiscal_year, id, number, request_date, requester_id, requester_name, beneficiary_id, beneficiary_detail_code,
                         beneficiary_name, purpose_group_id, purpose_group_name, purpose, amount, currency, method, priority, pay_from_kind, pay_from_id, transfer_to_account_id,
                         state, recorded_by)
                     VALUES (1405, %s, 990047, '2026-11-21', %s, 'r', %s, '', 'بانک ملی – 0202-1', '00000000-0000-0000-0000-000000000000', 'نقل و انتقال بین بانک‌های شرکت', 'تأمین موجودی',
                             1000, 'IRR', 'OwnAccountTransfer', 1, 'BankAccount', %s, %s, 'Registered', 'clerk')""",
                  (request, uuid.uuid4(), uuid.uuid4(), uuid.uuid4(), uuid.uuid4()))
        c.execute("SELECT cashflow.close_fiscal_year(1404)")
        try:
            result = subprocess.run([str(HERE / "apply.sh"), params["dbname"]], env=env, capture_output=True, text=True)
            assert result.returncode == 0, result.stderr[-2000:]
            assert c.execute("SELECT max_per_order_remote, max_count_per_day FROM cashflow.transfer_limit WHERE method = 'Paya' AND bank_key = ''").fetchone() == (7_000_000_000, None)
            with pytest.raises(psycopg.errors.RaiseException):  # a transfer of a closed year is frozen, also after the scripts ran again
                c.execute("UPDATE cashflow.bank_transfer SET description = 'x' WHERE id = %s", (old,))
        finally:
            c.execute("UPDATE cashflow.fiscal_period SET status = 'Open' WHERE fiscal_year = 1404")
            for t in ("cashflow.instrument_event_fy1404", "cashflow.receipt_fy1404", "cashflow.voucher_fy1404", "cashflow.instrument_file_fy1404", "cashflow.bank_transfer_fy1404",
                      "requests.payment_request_fy1404", "requests.request_file_fy1404"):
                c.execute(f"DROP TRIGGER IF EXISTS closed_year_guard ON {t}")
            c.execute("DELETE FROM cashflow.bank_transfer WHERE id = ANY(%s)", ([old, newest],))
            c.execute("DELETE FROM cashflow.voucher WHERE id = %s", (voucher,))
            c.execute("DELETE FROM requests.payment_request WHERE id = %s", (request,))
            c.execute("UPDATE cashflow.transfer_limit SET max_per_order_remote = 3000000000, max_count_per_day = 5 WHERE method = 'Paya' AND bank_key = ''")


def test_a_request_for_a_transfer_between_the_companys_accounts_names_both_accounts(db):
    # 050_requests_own_account_transfer.sql (owner, 21 Nov 2026, answer to Q82: every transfer needs a payment request and its approval).
    add = """INSERT INTO requests.payment_request (fiscal_year, id, number, request_date, requester_id, requester_name, beneficiary_id, beneficiary_detail_code,
                 beneficiary_name, purpose_group_id, purpose_group_name, purpose, amount, currency, method, priority, transfer_account, pay_from_kind, pay_from_id,
                 transfer_to_account_id, state, recorded_by)
             VALUES (1405, %s, %s, '2026-11-21', %s, 'r', %s, '', 'بانک ملی – 0202-1', %s, 'نقل و انتقال بین بانک‌های شرکت', 'تأمین موجودی', 1000, 'IRR', %s, 1, %s, %s, %s, %s,
                     'Registered', 'clerk')"""
    source, destination = uuid.uuid4(), uuid.uuid4()
    row = lambda n, method="OwnAccountTransfer", account=None, kind="BankAccount", pay_from=source, to=destination: (
        uuid.uuid4(), n, uuid.uuid4(), to or uuid.uuid4(), uuid.UUID(int=0), method, account, kind, pay_from, to)
    with psycopg.connect(db) as c:
        c.execute("SET ROLE requests_svc")
        c.execute(add, row(990100))
        for bad in (row(990101, to=None),                               # the receiving account is required
                    row(990101, pay_from=None, kind=None),              # and the account the money leaves
                    row(990101, to=source),                             # two different accounts
                    row(990101, kind="CashDesk"),                       # between bank accounts
                    row(990101, method="Transfer", account="IR1")):     # another kind of request has no receiving company account
            with pytest.raises(psycopg.errors.CheckViolation):
                with c.transaction():
                    c.execute(add, bad)
        c.rollback()


def test_a_payment_sheet_is_numbered_once_per_kind_written_once_and_has_its_voucher(db):
    # 053_cashflow_payments.sql: payment sheets («برگ پرداخت») of cheques, cash and notes; their vouchers are step 0 like a receipt's.
    add = """INSERT INTO cashflow.payment (fiscal_year, id, kind, number, payment_date, payment_request_id, beneficiary_detail_code, total, currency,
                 total_rial, state, data, recorded_by, recorded_at)
             VALUES (1405, %s, %s, %s, '2026-11-29', %s, '300001', 1000, 'IRR', 1000, 'Recorded', '{}', 'treasurer', now())"""
    voucher = """INSERT INTO cashflow.voucher (fiscal_year, id, source, source_id, step, operation, voucher_date, lines, total_rial, confirmed_by, confirmed_at)
                 VALUES (1405, %s, 'Payment', %s, %s, 'پرداخت نقدی', '2026-11-29', '[]', 1000, 'treasurer', now())"""
    with psycopg.connect(db) as c:
        names = {r[0] for r in c.execute("SELECT relname FROM pg_class WHERE relname LIKE 'payment_fy14%'")}
        assert {"payment_fy1404", "payment_fy1405"} <= names
        c.execute("SET ROLE cashflow_svc")
        sheet = uuid.uuid4()
        c.execute(add, (sheet, "Cash", 1, uuid.uuid4()))
        c.execute(add, (uuid.uuid4(), "Cheques", 1, uuid.uuid4()))          # every kind has its own numbers
        c.execute(voucher, (uuid.uuid4(), sheet, 0))
        for statement, args, error in (
            (add, (uuid.uuid4(), "Cash", 1, uuid.uuid4()), psycopg.errors.UniqueViolation),       # a number once per kind and year
            (add, (uuid.uuid4(), "Wire", 2, uuid.uuid4()), psycopg.errors.CheckViolation),        # an unknown kind (046 added Transfer)
            (voucher, (uuid.uuid4(), uuid.uuid4(), 1), psycopg.errors.CheckViolation),            # a sheet's voucher is step 0
            (voucher, (uuid.uuid4(), sheet, 0), psycopg.errors.UniqueViolation),                  # and confirmed once
            ("UPDATE cashflow.payment SET total = 1", (), psycopg.errors.InsufficientPrivilege),   # written once
            ("DELETE FROM cashflow.payment", (), psycopg.errors.InsufficientPrivilege),
        ):
            with pytest.raises(error):
                with c.transaction():
                    c.execute(statement, args)
        c.execute("INSERT INTO cashflow.payment_number (fiscal_year, kind, last_number) VALUES (1405, 'Notes', 1)")
        c.execute("INSERT INTO cashflow.voucher_account (account_key, ledger_account_code) VALUES ('NotesPayable', '3101') "
                  "ON CONFLICT (account_key) DO NOTHING")
        c.rollback()


def test_a_petty_cash_statement_is_numbered_once_a_year_changed_but_not_deleted_and_has_its_voucher(db):
    # 054_cashflow_petty_cash.sql: «ثبت پرداخت های تنخواه گردان», drafts and recorded statements, a voucher at step 0.
    add = """INSERT INTO cashflow.petty_cash_statement (fiscal_year, id, number, statement_date, fund_id, holder_detail_code, approved_total, state, data)
             VALUES (1405, %s, %s, '2026-11-29', %s, '500001', 1000, %s, '{}')"""
    voucher = """INSERT INTO cashflow.voucher (fiscal_year, id, source, source_id, step, operation, voucher_date, lines, total_rial, confirmed_by, confirmed_at)
                 VALUES (1405, %s, 'PettyCash', %s, %s, 'پرداخت تنخواه گردان', '2026-11-29', '[]', 1000, 'treasurer', now())"""
    with psycopg.connect(db) as c:
        names = {r[0] for r in c.execute("SELECT relname FROM pg_class WHERE relname LIKE 'petty_cash_statement_fy14%'")}
        assert {"petty_cash_statement_fy1404", "petty_cash_statement_fy1405"} <= names
        c.execute("SET ROLE cashflow_svc")
        sheet = uuid.uuid4()
        c.execute(add, (sheet, 1, uuid.uuid4(), "Draft"))
        c.execute("UPDATE cashflow.petty_cash_statement SET state = 'Recorded', version = version + 1 WHERE id = %s", (sheet,))
        c.execute(voucher, (uuid.uuid4(), sheet, 0))
        for statement, args, error in (
            (add, (uuid.uuid4(), 1, uuid.uuid4(), "Draft"), psycopg.errors.UniqueViolation),       # a number once a year
            (add, (uuid.uuid4(), 2, uuid.uuid4(), "Paid"), psycopg.errors.CheckViolation),
            (voucher, (uuid.uuid4(), uuid.uuid4(), 3), psycopg.errors.CheckViolation),              # step 0
            ("DELETE FROM cashflow.petty_cash_statement", (), psycopg.errors.InsufficientPrivilege),
        ):
            with pytest.raises(error):
                with c.transaction():
                    c.execute(statement, args)
        c.rollback()


def test_a_blank_note_is_used_once_a_batch_keeps_its_range_and_used_notes_stay(db):
    # 055_cashflow_blank_notes.sql: «دفتر سفته‌های سفید» (owner's answer to QE10).
    book = """INSERT INTO cashflow.blank_note_book (id, first_serial, last_serial, serial_digits, ceiling, purchased_on)
              VALUES (%s, %s, %s, %s, %s, '2026-11-22')"""
    sheet = "INSERT INTO cashflow.blank_note_sheet (blank_note_book_id, serial, sheet_use, reason) VALUES (%s, %s, %s, %s)"
    with psycopg.connect(db) as c:
        c.execute("SET ROLE cashflow_svc")
        a, b = uuid.uuid4(), uuid.uuid4()
        c.execute(book, (a, 4501, 4510, 7, 500_000_000))
        c.execute(book, (b, 7001, 7010, 4, 1_000))
        c.execute(sheet, (a, 4501, "Issued", None))
        c.execute(sheet, (a, 4502, "Voided", "مخدوش شد"))
        c.execute("DELETE FROM cashflow.blank_note_book WHERE id = %s", (b,))   # an unused batch may go
        for statement, args, error in (
            (sheet, (a, 4501, "Issued", None), psycopg.errors.UniqueViolation),            # a note once
            (sheet, (a, 4503, "Voided", None), psycopg.errors.CheckViolation),             # a voided note has its reason
            (sheet, (a, 4504, "Issued", "x"), psycopg.errors.CheckViolation),
            (sheet, (a, 4505, "Lost", None), psycopg.errors.CheckViolation),
            (book, (uuid.uuid4(), 10, 9, 2, 1), psycopg.errors.CheckViolation),
            (book, (uuid.uuid4(), 1, 501, 3, 1), psycopg.errors.CheckViolation),            # at most 500 notes
            (book, (uuid.uuid4(), 1, 5, 2, 0), psycopg.errors.CheckViolation),              # a ceiling above zero
            ("DELETE FROM cashflow.blank_note_book WHERE id = %s", (a,), psycopg.errors.ForeignKeyViolation),
            ("DELETE FROM cashflow.blank_note_sheet", (), psycopg.errors.InsufficientPrivilege),
            ("UPDATE cashflow.blank_note_sheet SET reason = 'x'", (), psycopg.errors.InsufficientPrivilege),
        ):
            with pytest.raises(error):
                with c.transaction():
                    c.execute(statement, args)
        c.rollback()


def test_a_transfer_sheet_is_a_payment_kind_numbered_on_its_own(db):
    # 056_cashflow_transfer_payments.sql: «نقل و انتقال» and «کارت به کارت» (owner's answer to QE11).
    add = """INSERT INTO cashflow.payment (fiscal_year, id, kind, number, payment_date, payment_request_id, beneficiary_detail_code, total, currency,
                                         total_rial, state, data, recorded_by, recorded_at)
             VALUES (1405, %s, %s, 1, '2026-11-29', %s, '300001', 1000, 'IRR', 1000, 'Recorded', '{}', 'treasurer', now())"""
    with psycopg.connect(db) as c:
        c.execute("SET ROLE cashflow_svc")
        c.execute(add, (uuid.uuid4(), "Transfer", uuid.uuid4()))
        c.execute("INSERT INTO cashflow.payment_number (fiscal_year, kind, last_number) VALUES (1405, 'Transfer', 1)")
        for statement, args in ((add, (uuid.uuid4(), "Transfer", uuid.uuid4())), (add, (uuid.uuid4(), "Wire", uuid.uuid4()))):
            with pytest.raises((psycopg.errors.UniqueViolation, psycopg.errors.CheckViolation)):
                with c.transaction():
                    c.execute(statement, args)
        c.rollback()




def test_a_payment_request_waits_for_the_treasurer_without_a_payment_method(db):
    # 057_requests_payment_method_by_treasurer.sql (owner, 29 Nov 2026; numbered 043 on pull request #27): the requester registers without «نحوه پرداخت», the treasurer
    # completes it and the request is pending approval; requests registered before keep their method and become pending approval.
    add = """INSERT INTO requests.payment_request (fiscal_year, id, number, request_date, requester_id, requester_name, beneficiary_id,
                 beneficiary_detail_code, beneficiary_name, purpose_group_id, purpose_group_name, purpose, amount, currency, method, priority,
                 transfer_account, state, recorded_by, payment_set_by)
             VALUES (1405, %s, %s, '2026-11-29', %s, 'الف', %s, '300200', 'ب', %s, 'خرید', 'خرید', 1000, 'IRR', %s, 1, %s, %s, 'test', %s)"""
    waiting, old = uuid.uuid4(), uuid.uuid4()
    with psycopg.connect(db) as c:
        c.execute("SET ROLE requests_svc")

        def request(rid, number, method, state, transfer=None, set_by=None):
            c.execute(add, (rid, number, uuid.uuid4(), uuid.uuid4(), uuid.uuid4(), method, transfer, state, set_by))

        request(waiting, 9001, None, "Registered")
        request(uuid.uuid4(), 9002, "Cash", "PendingApproval", set_by="treasurer")
        request(old, 9003, "Cash", "Registered")  # as registered before the two stages
        for bad in (
            lambda: request(uuid.uuid4(), 9004, None, "PendingApproval"),                                # pending approval needs a method
            lambda: request(uuid.uuid4(), 9005, None, "Registered", transfer="IR460120000000003123456789"),  # nothing of a method without one
            lambda: request(uuid.uuid4(), 9006, "Cash", "Waiting"),                                      # known states only
            lambda: request(uuid.uuid4(), 9007, None, "Returned"),                                      # returned (QD4) with its reason
        ):
            with pytest.raises(psycopg.errors.CheckViolation):
                with c.transaction():
                    bad()
        # Answer to QJ1 (30 Nov 2026): the received cheque of «ثبت انتقال (خرج چک)» and the receiving company account of «نقل و انتقال بین
        # بانک‌های شرکت» belong to «نحوه پرداخت» too, so a request without a method carries neither.
        for column_values in (
            "cheque_id = gen_random_uuid(), cheque_number = '445566', cheque_payer = 'فروشگاه آفتاب'",
            "transfer_to_account_id = gen_random_uuid()",
        ):
            with pytest.raises(psycopg.errors.CheckViolation) as refused:
                with c.transaction():
                    c.execute(f"UPDATE requests.payment_request SET {column_values} WHERE id = %s", (waiting,))
            if column_values.startswith("cheque_id"):
                assert refused.value.diag.constraint_name == "payment_request_method_when_needed"
        c.execute("""UPDATE requests.payment_request SET state = 'Returned', return_reason = 'فاکتور ندارد', returned_by = 'treasurer'
                     WHERE id = %s""", (waiting,))
        c.execute("UPDATE requests.payment_request SET state = 'Registered' WHERE id = %s", (waiting,))
        c.commit()

    # Every start applies the scripts again: the older request becomes pending approval, the new one keeps waiting for the treasurer.
    with psycopg.connect(db, autocommit=True) as c:
        c.execute("SET ROLE treasury_owner")
        c.execute((HERE / "057_requests_payment_method_by_treasurer.sql").read_text(encoding="utf-8"))
        states = dict(c.execute("SELECT id, state FROM requests.payment_request WHERE id = ANY(%s)", ([waiting, old],)).fetchall())
        assert states == {waiting: "Registered", old: "PendingApproval"}


def test_a_row_added_to_the_voucher_template_has_its_own_title(db):
    # 058_cashflow_voucher_template_rows.sql (owner, 30 Nov 2026): «حساب جدید» on «شابلون اسناد خزانه داری»; the same account may be on
    # several rows, a title may not («کنترل شرح تکراری»); cashflow-svc writes and removes them.
    add = "INSERT INTO cashflow.voucher_template_row (id, title, title_key, ledger_account_code) VALUES (gen_random_uuid(), %s, %s, %s)"
    with psycopg.connect(db) as c:
        c.execute("SET ROLE cashflow_svc")
        c.execute(add, ("سپرده‌های دریافتی", "سپردههایدریافتی", "3105"))
        c.execute(add, ("سپرده‌های پرداختی", "سپردههایپرداختی", "3105"))  # the same account on another row
        with pytest.raises(psycopg.errors.UniqueViolation):
            with c.transaction():
                c.execute(add, ("سپرده های دریافتی", "سپردههایدریافتی", "3106"))
        for bad in (("", "x", "3105"), ("عنوان", "عنوان", " ")):
            with pytest.raises(psycopg.errors.CheckViolation):
                with c.transaction():
                    c.execute(add, bad)
        c.execute("DELETE FROM cashflow.voucher_template_row WHERE ledger_account_code = '3105'")
        c.commit()


def test_the_card_methods_the_transfer_kind_and_the_beneficiary_card(db):
    # 059 and 060 (owner's report no. 3 on the cloud treasury, 30 Nov 2026, items 4–6): «بانک به کارت» and «صندوق به کارت» go to the
    # beneficiary's card like card to card; a transfer says Paya, Satna, Pol or internal; card to card may name the company's card; a
    # beneficiary keeps a 16-digit card that no other entry has.
    add = """INSERT INTO requests.payment_request (fiscal_year, id, number, request_date, requester_id, requester_name, beneficiary_id,
                 beneficiary_detail_code, beneficiary_name, purpose_group_id, purpose_group_name, purpose, amount, currency, method, priority,
                 transfer_account, card_number, pay_from_kind, pay_from_id, transfer_kind, source_card, state, recorded_by, payment_set_by)
             VALUES (1405, %s, %s, '2026-11-30', %s, 'الف', %s, '300200', 'ب', %s, 'خرید', 'خرید', 1000, 'IRR', %s, 1, %s, %s, %s, %s, %s, %s,
                     'PendingApproval', 'test', 'treasurer')"""
    card = "6037991234567893"
    with psycopg.connect(db) as c:
        c.execute("SET ROLE requests_svc")
        number = iter(range(9101, 9200))

        def request(method, transfer=None, to_card=None, from_kind=None, from_id=None, kind=None, source=None):
            c.execute(add, (uuid.uuid4(), next(number), uuid.uuid4(), uuid.uuid4(), uuid.uuid4(), method, transfer, to_card, from_kind, from_id, kind, source))

        request("BankToCard", to_card=card, from_kind="BankAccount", from_id=uuid.uuid4())
        request("CashDeskToCard", to_card=card, from_kind="CashDesk", from_id=uuid.uuid4())
        request("CardToCard", to_card=card, from_kind="BankAccount", from_id=uuid.uuid4(), source="5022291234567897")
        request("Transfer", transfer="IR460120000000003123456789", kind="Satna")
        request("Transfer", transfer="IR460120000000003123456789")  # set before 060: no kind
        for bad in (
            lambda: request("BankToCard"),                                                          # no card
            lambda: request("Cash", to_card=card),                                                 # a card on another method
            lambda: request("Cash", kind="Paya"),                                                  # a kind on another method
            lambda: request("Transfer", transfer="IR460120000000003123456789", kind="Swift"),      # known kinds only
            lambda: request("BankToCard", to_card=card, source="5022291234567897"),                # a company card on card to card only
            lambda: request("CardToCard", to_card=card, source="5022291234567897"),                # with the account it belongs to
            lambda: request("CardToCard", to_card=card, from_kind="BankAccount", from_id=uuid.uuid4(), source="5022"),  # 16 digits
        ):
            with pytest.raises(psycopg.errors.CheckViolation):
                with c.transaction():
                    bad()
        c.commit()

    with psycopg.connect(db) as c:
        c.execute("SET ROLE reference_svc")
        add_party = """INSERT INTO reference.beneficiary (id, detail_code, legal_name, card_number) VALUES (%s, %s, 'آزمایشی', %s)"""
        c.execute(add_party, (uuid.uuid4(), "97" + uuid.uuid4().hex[:6], card))
        with pytest.raises(psycopg.errors.UniqueViolation):
            with c.transaction():
                c.execute(add_party, (uuid.uuid4(), "97" + uuid.uuid4().hex[:6], card))
        with pytest.raises(psycopg.errors.CheckViolation):
            with c.transaction():
                c.execute(add_party, (uuid.uuid4(), "97" + uuid.uuid4().hex[:6], "6037-9912"))
        c.commit()


def test_a_cheque_type_belongs_to_one_scope_and_keeps_its_layout(db):
    # 061 (owner's answers to Q12–Q14, 1 Dec 2026): a type for all banks, one bank or one account, each print type once per scope; the layout
    # is a JSON object.
    add = """INSERT INTO cashflow.cheque_format (id, number, bank_account_id, bank_id, print_type, layout)
             VALUES (gen_random_uuid(), %s, %s, %s, 'OldSmall', %s)"""
    bank, account = uuid.uuid4(), uuid.uuid4()
    with psycopg.connect(db) as c:
        c.execute("SET ROLE cashflow_svc")
        c.execute(add, (9101, None, bank, '{"widthMm": 175, "heightMm": 80, "fields": []}'))
        c.execute(add, (9102, account, None, None))
        for bad, error in (
            ((9103, account, uuid.uuid4(), None), psycopg.errors.CheckViolation),   # an account and a bank at once
            ((9104, None, None, '[1, 2]'), psycopg.errors.CheckViolation),          # a layout is an object
            ((9105, None, bank, None), psycopg.errors.UniqueViolation),             # once per bank and print type
        ):
            with pytest.raises(error):
                with c.transaction():
                    c.execute(add, bad)
        c.commit()


def test_a_print_is_numbered_once_and_a_voided_sheet_keeps_its_scan(db):
    # 063 and 064 (cheque printing, steps 3 and 4; owner's answer to Q17): every print with its user and time, a reason after the first;
    # a voided sheet with its reason and scan, never "voided" into itself.
    cheque = uuid.uuid4()
    with psycopg.connect(db) as c:
        c.execute("SET ROLE cashflow_svc")
        add_print = "INSERT INTO cashflow.cheque_print (id, instrument_id, sequence, printed_by, printed_at, reason) VALUES (gen_random_uuid(), %s, %s, 'u', now(), %s)"
        c.execute(add_print, (cheque, 1, None))
        add_void = """INSERT INTO cashflow.cheque_sheet_void (id, instrument_id, cheque_book_id, voided_number, new_number, reason, file_name, content_type, data, voided_by, voided_at)
                      VALUES (gen_random_uuid(), %s, gen_random_uuid(), %s, %s, 'گیر کاغذ', 'v.jpg', 'image/jpeg', '\\xffd8ff', 'u', now())"""
        c.execute(add_void, (cheque, '100100', '100101'))
        for sql, args, error in (
            (add_print, (cheque, 1, 'x'), psycopg.errors.UniqueViolation),     # one print per sequence
            (add_print, (cheque, 2, None), psycopg.errors.CheckViolation),     # a reason after the first print
            (add_void, (cheque, '100101', '100101'), psycopg.errors.CheckViolation),  # a sheet is not voided into itself
        ):
            with pytest.raises(error):
                with c.transaction():
                    c.execute(sql, args)
        c.commit()
