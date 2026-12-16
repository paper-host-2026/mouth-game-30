@echo off
chcp 65001 > nul
cd /d "%~dp0"
where node > nul 2>&1
if errorlevel 1 (
  echo Node.js が見つかりません。https://nodejs.org/ja から LTS 版を入れてから、もう一度ダブルクリックしてください。
  pause
  exit /b 1
)
echo 教室サーバーを起動します。この黒い画面は、遊び終わるまで閉じないでください。
echo Windows のファイアウォールの確認が出たら「プライベート ネットワーク」で許可してください。
start "" /min cmd /c "timeout /t 2 > nul & start http://localhost:8080/"
node server\server.js
pause
