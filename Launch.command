#!/bin/bash
set -e
cd "$(dirname "$0")"
url=http://127.0.0.1:5090
if curl -fsS "$url/health" >/dev/null 2>&1; then open "$url"; exit; fi
export LocalDatabase="Data Source=$PWD/src/desk.db"
if [ ! -f src/desk.db ]; then
  read -rs -p 'Initial local staff password: ' AdminPassword
  export AdminPassword
fi
cd artifacts/mac
(for i in {1..40}; do if curl -fsS "$url/health" >/dev/null 2>&1; then open "$url"; break; fi; sleep 1; done) &
ASPNETCORE_ENVIRONMENT=Development exec ./EventDesk --urls "$url"
