#!/bin/bash
# TLS-only check of a deployed sync service (OLY-19 §16 Stage 5; D207). Run from any computer outside the server:
#   bash deploy/check-tls.sh sync.example-practice.com
# Read-only: it signs in to nothing and changes nothing. Exit 0 when every check passes.
set -uo pipefail
host=${1:?usage: check-tls.sh <domain>}
failed=0
check() { if eval "$1"; then echo "ok   $2"; else echo "FAIL $2"; failed=1; fi; }

https=$(curl -s -D - "https://$host/health" --max-time 10 | tr -d '\r')
check '[[ "$https" == *" 200"* && "$https" == *"\"status\":\"ok\""* ]]' "https://$host/health answers ok with a trusted certificate"
check '[[ "${https,,}" == *"strict-transport-security: max-age="* ]]' 'HSTS is sent'
check '[[ "${https,,}" != *$'"'"'\nserver:'"'"'* ]]' 'no Server header'

http=$(curl -s -D - -o /dev/null "http://$host/health" --max-time 10 | tr -d '\r')
check '[[ "$http" =~ ^HTTP/[0-9.]+\ 30[178] && "${http,,}" == *"location: https://"* ]]' 'plain HTTP only redirects to HTTPS'
check '[[ "$http" != *"\"status\""* ]]' 'plain HTTP returns no content'

check '! curl -s --max-time 5 --tlsv1.1 --tls-max 1.1 "https://$host/health" >/dev/null 2>&1' 'TLS 1.0 and 1.1 are refused'
check 'curl -s --max-time 5 --tlsv1.2 --tls-max 1.2 "https://$host/health" >/dev/null' 'TLS 1.2 works'
check 'curl -s --max-time 5 --tlsv1.3 "https://$host/health" >/dev/null' 'TLS 1.3 works'
check '! curl -s --max-time 5 "http://$host:8080/health" >/dev/null 2>&1' 'the service port 8080 is not reachable'

expiry=$(echo | openssl s_client -connect "$host:443" -servername "$host" 2>/dev/null | openssl x509 -noout -enddate 2>/dev/null | cut -d= -f2)
if [[ -n "$expiry" ]]; then echo "info certificate valid until $expiry"; else echo "FAIL could not read the certificate"; failed=1; fi

[[ $failed -eq 0 ]] && echo "TLS CHECK PASSED" || echo "TLS CHECK FAILED"
exit $failed
