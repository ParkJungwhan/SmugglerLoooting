#!/bin/zsh -f
# 배포 폴더(~/server/SmugglerLooting)에서 서버를 실행한다.
#   ./run.sh [dotnet 경로]
set -euo pipefail
unsetopt bgnice
umask 077

cd "${0:A:h}"
mkdir -p logs

export ASPNETCORE_ENVIRONMENT=Production
# The .NET console formatter uses the process's local time.
export TZ=Asia/Seoul

DOTNET="${1:-/usr/local/share/dotnet/dotnet}"

# 127.0.0.1에만 바인딩: 외부 접근은 Cloudflare 터널(looting.smuggler.info → http://127.0.0.1:50600)로만.
# Replace this shell so launchd tracks the server PID and delivers SIGTERM directly.
exec "$DOTNET" LoootCreate.dll --urls http://127.0.0.1:50600 \
  > >(/usr/sbin/rotatelogs -n 3 -L logs/current.log logs/server.log 2M) 2>&1
