#!/usr/bin/env bash
# Checks a running compact deployment end to end through the gateway: screens, micro-frontend, Keycloak, API + PostgreSQL.
# Usage: deploy/smoke-test.sh [base-url]        (default http://localhost:8080)
# Writes one test cheque (bank "SMOKE-TEST"). Use on a test server only, never on a client's live data.
set -euo pipefail
base="${1:-http://localhost:8080}"
fail() { echo "FAIL: $*" >&2; exit 1; }
status() { curl -s -o /dev/null -w '%{http_code}' "$@"; }

# Wait until the API answers (containers may still be starting).
for _ in $(seq 1 60); do
  [[ "$(status "$base/api/cashflow/instruments/00000000-0000-0000-0000-000000000000")" == 404 ]] && break
  sleep 2
done

[[ "$(status "$base/")" == 200 ]] || fail "shell does not load"
location="$(curl -s -o /dev/null -w '%{redirect_url}' "$base/receipts")"
[[ "$location" == "$base/receipts/" ]] || fail "/receipts redirects to '$location' instead of '$base/receipts/'"
[[ "$(status "$base/remotes/receipts/mf-manifest.json")" == 200 ]] || fail "receipts micro-frontend manifest missing"
[[ "$(status "$base/remotes/receipts/remoteEntry.js")" == 200 ]] || fail "receipts micro-frontend entry missing"
[[ "$(status "$base/remotes/basic-info/mf-manifest.json")" == 200 ]] || fail "basic information micro-frontend manifest missing"
[[ "$(status "$base/remotes/requests/mf-manifest.json")" == 200 ]] || fail "payment requests micro-frontend manifest missing"
[[ "$(status "$base/remotes/payments/mf-manifest.json")" == 200 ]] || fail "payments micro-frontend manifest missing"
[[ "$(status "$base/remotes/payments/remoteEntry.js")" == 200 ]] || fail "payments micro-frontend entry missing"

# Basic Information (reference-svc -> PostgreSQL as reference_svc): the default lists are there on a new database.
for _ in $(seq 1 60); do
  [[ "$(status "$base/api/reference/banks")" == 200 ]] && break
  sleep 2
done
curl -sf "$base/api/reference/banks" | grep -q 'بانک ملت' || fail "bank names list (reference-svc) is missing or empty"
curl -sf "$base/api/reference/currencies" | grep -q '"code":"IRR"' || fail "currency list has no Rial"
# «مشخصات شرکت»: the company's name and logo for the top bar of every screen, and its city for «خارج از مرکز» (schemas 037, 038).
company="$(curl -sf "$base/api/reference/company")" || fail "company particulars (reference-svc) are not served"
grep -q '"nationalId"' <<<"$company" && grep -q '"cityName"' <<<"$company" || fail "company particulars lack the official details or the city"
# Owner's report no. 8 (schema 051): the two lists of persons with a signature, and the forms' question "who holds a permission here?".
[[ "$(status "$base/api/reference/signatories?includeInactive=true")" == 200 ]] || fail "authorised signatories (reference-svc) are not served"
curl -sf "$base/api/reference/permission-holders/operations" | grep -q '"NoteReceipt"' || fail "the list of treasury operations (reference-svc) is not served"
[[ "$(status "$base/api/reference/permission-holders/for/NoteReceipt")" == 200 ]] || fail "permission holders of an operation (reference-svc) are not served"

# Bank accounts (accounts-svc -> PostgreSQL as accounts_svc).
for _ in $(seq 1 60); do
  [[ "$(status "$base/api/accounts/bank-accounts?includeInactive=true")" == 200 ]] && break
  sleep 2
done
[[ "$(status "$base/api/accounts/bank-accounts?includeInactive=true")" == 200 ]] || fail "bank account list (accounts-svc) does not answer"

# Payment requests (requests-svc -> PostgreSQL as requests_svc).
for _ in $(seq 1 60); do
  [[ "$(status "$base/api/requests/payment-requests?year=1405")" == 200 ]] && break
  sleep 2
done
[[ "$(status "$base/api/requests/payment-requests?year=1405")" == 200 ]] || fail "payment request list (requests-svc) does not answer"

# Keycloak must advertise the address users actually use (host and port), or logins and token checks fail.
for _ in $(seq 1 60); do
  issuer="$(curl -s "$base/auth/realms/master/.well-known/openid-configuration" | grep -o '"issuer":"[^"]*"' || true)"
  [[ -n "$issuer" ]] && break
  sleep 2
done
[[ "$issuer" == "\"issuer\":\"$base/auth/realms/master\"" ]] || fail "Keycloak issuer is $issuer, expected $base/auth/realms/master"

# Receive a cheque, read it back, register it in Sayad, deposit it (API -> PostgreSQL as cashflow_svc).
key="smoke-$(date +%s)-$RANDOM"
body='{"kind":"OrdinaryCheque","number":"'"$RANDOM"'","bankName":"SMOKE-TEST","amount":{"amount":1000000},"receivedOn":"1405/08/19","dueDate":"1405/09/30","drawerId":"5b1d3c6e-2f43-4a51-9a5b-0c3e1d2f4a11","drawerName":"Smoke test","purpose":"Smoke test"}'
created="$(curl -s -D - -o /dev/null -X POST "$base/api/cashflow/instruments/received" -H 'Content-Type: application/json' -H "Idempotency-Key: $key" -d "$body")"
grep -q '^HTTP/[0-9.]* 201' <<<"$created" || fail "receiving a cheque: $(head -1 <<<"$created")"
path="$(grep -i '^location:' <<<"$created" | tr -d '\r' | awk '{print $2}')"
curl -sf "$base$path" | grep -q '"state":"InCashDesk"' || fail "reading the cheque back"
# Rule N3 (owner, 18 Nov 2026): a cheque is not deposited at the bank before the step «ثبت صیادی».
[[ "$(status -X POST "$base$path/actions/DepositForCollection" -H 'Content-Type: application/json' -H "Idempotency-Key: $key-early" -d '{"date":"1405/08/20","destination":"Smoke account"}')" == 422 ]] || fail "a cheque without Sayad registration was deposited"
[[ "$(status -X POST "$base$path/actions/RegisterSayad" -H 'Content-Type: application/json' -H "Idempotency-Key: $key-sayad" -d '{"date":"1405/08/19"}')" == 201 ]] || fail "registering the cheque in Sayad"
curl -sf "$base$path" | grep -q '"state":"SayadRegistered"' || fail "state after the Sayad registration"
[[ "$(status -X POST "$base$path/actions/DepositForCollection" -H 'Content-Type: application/json' -H "Idempotency-Key: $key-deposit" -d '{"date":"1405/08/20","destination":"Smoke account"}')" == 201 ]] || fail "depositing the cheque"
curl -sf "$base$path" | grep -q '"state":"DepositedForCollection"' || fail "state after deposit"

# Transfers between the company's own bank accounts (owner's report no. 7; schema 049): the limits start with the owner's figures
# and the year's transfers can be listed.
curl -sf "$base/api/cashflow/transfer-limits" | grep -q '"method":"Satna","bankId":null,"minPerOrder":2000000000' || fail "transfer limits (schema 049) are not served with the starting figures"
[[ "$(status "$base/api/cashflow/transfers?year=1405")" == 200 ]] || fail "the list of transfers between bank accounts does not answer"

echo "OK: shell, receipts, basic information, payment requests and payments micro-frontends, Keycloak, and the cashflow, reference, accounts and requests APIs with PostgreSQL work at $base"
