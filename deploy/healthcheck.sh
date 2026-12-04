#!/bin/bash
# Container health check: GET /health on the service's own port, without curl or wget in the image.
# Healthy only on "200" and {"status":"ok"} (the row store answers); anything else, or no answer in 4 s, is unhealthy.
exec 3<>/dev/tcp/127.0.0.1/8080 || exit 1
printf 'GET /health HTTP/1.0\r\nHost: localhost\r\n\r\n' >&3
answer=$(timeout 4 cat <&3)
[[ "$answer" == "HTTP/1.1 200"* && "$answer" == *'"status":"ok"'* ]]
