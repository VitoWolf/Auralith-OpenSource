#!/usr/bin/env bash
set -euo pipefail
name=auralith-connect-ci
volume=auralith-connect-ci-data
key=$(openssl rand -hex 32)
cleanup(){ docker rm -f "$name" >/dev/null 2>&1 || true; docker volume rm "$volume" >/dev/null 2>&1 || true; }
trap cleanup EXIT
cleanup
docker build -t auralith-connect:ci -f deploy/Dockerfile .
docker volume create "$volume" >/dev/null
start(){
 docker run -d --name "$name" -p 127.0.0.1:18787:8787 --read-only --tmpfs /tmp --cap-drop ALL --security-opt no-new-privileges -e AURALITH_SIGNUP_KEY="$key" -v "$volume":/data auralith-connect:ci >/dev/null
 for i in $(seq 1 40); do if curl -fsS http://127.0.0.1:18787/healthz >/dev/null 2>&1; then return; fi; sleep 1; done
 docker logs "$name"; return 1
}
start
base=http://127.0.0.1:18787
test "$(curl -s -o /dev/null -w '%{http_code}' -X POST -H 'Content-Type: application/json' -d '{"name":"No"}' "$base/api/new")" = 403
token=$(curl -fsS -X POST -H 'Content-Type: application/json' -d "$(jq -nc --arg key "$key" '{name:"Smoke PC",signupKey:$key}')" "$base/api/new" | jq -er .token)
curl -fsS -H "Authorization: Bearer $token" "$base/api/devices" | jq -e '.devices|length==1' >/dev/null
docker rm -f "$name" >/dev/null
start
curl -fsS -H "Authorization: Bearer $token" "$base/api/devices" | jq -e '.devices[0].name=="Smoke PC"' >/dev/null
echo 'PASS Docker private signup and persistent restart'
