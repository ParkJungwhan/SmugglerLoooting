#!/bin/zsh -f
# 서버를 빌드해서 배포 폴더에 올린다. (컨테이너 미사용)
#   deploy/deploy.sh [배포 폴더]   기본: ~/server/SmugglerLooting
# 실행 중인 서버는 건드리지 않는다. 배포 후 재시작은 따로 한다.
set -euo pipefail

ROOT="${0:A:h:h}"
DEST="${1:-$HOME/server/SmugglerLooting}"
LABEL="local.smugglerlooting"

mkdir -p "$DEST/logs"

dotnet publish "$ROOT/LoootCreate/LoootCreate.csproj" -c Release -o "$DEST" --nologo

install -m 755 "$ROOT/deploy/run.sh" "$DEST/run.sh"

# DB 접속 정보가 들어 있으므로 본인만 읽게 한다.
chmod 600 "$DEST/appsettings.json"

# launchd 등록용 plist (설치는 수동: ~/Library/LaunchAgents 로 복사 후 launchctl bootstrap)
cat > "$DEST/$LABEL.plist" <<EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
	<key>KeepAlive</key>
	<true/>
	<key>Label</key>
	<string>$LABEL</string>
	<key>ProgramArguments</key>
	<array>
		<string>$DEST/run.sh</string>
		<string>/usr/local/share/dotnet/dotnet</string>
	</array>
	<key>RunAtLoad</key>
	<true/>
	<key>WorkingDirectory</key>
	<string>$DEST</string>
</dict>
</plist>
EOF

echo "Deployed to $DEST"
