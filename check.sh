#!/bin/bash
# 맥에서 테스트와 컴파일을 한 번에 확인한다. 사용법: ./check.sh
# 앱 실행과 배포 빌드는 Windows에서 한다(build.bat).
set -euo pipefail
cd "$(dirname "$0")"
DOTNET="${DOTNET:-dotnet}"
command -v "$DOTNET" >/dev/null || { echo "dotnet이 없습니다. .NET 10 SDK를 설치하세요."; exit 1; }

# 산출물이 Dropbox에 동기화되지 않도록 복사본에서 돌린다.
# 맥의 임시 폴더는 바로가기 경로라 실제 경로로 바꾼다. 그대로 두면 테스트 자료가 엉뚱한 곳에 복사된다.
WORK="$(cd "$(mktemp -d)" && pwd -P)"
trap 'rm -rf "$WORK"' EXIT
mkdir -p "$WORK/app" "$WORK/test/tests"
cp -R ./*.cs ./*.xaml Icon1.ico App.config Core Properties Themes tools/mac-check/app.csproj "$WORK/app/"
cp -R Core "$WORK/test/"
cp -R tests/Data tests/*.cs tests/Tests.csproj "$WORK/test/tests/"

echo "[1/2] csproj에 빠진 파일 확인"
for f in *.cs Core/*.cs; do
    grep -qF "Include=\"${f//\//\\}\"" Poe2TradeSearch.csproj || { echo "실패: Poe2TradeSearch.csproj에 $f 가 없습니다."; exit 1; }
done

echo "[2/2] 테스트와 컴파일"
"$DOTNET" test "$WORK/test/tests/Tests.csproj" --nologo -v quiet >"$WORK/test.log" 2>&1 & TEST=$!
"$DOTNET" build "$WORK/app/app.csproj" -c Release --nologo -v quiet -clp:ErrorsOnly >"$WORK/build.log" 2>&1 & BUILD=$!
RESULT=0
wait $TEST || { echo "실패: 테스트"; cat "$WORK/test.log"; RESULT=1; }
wait $BUILD || { echo "실패: 컴파일"; cat "$WORK/build.log"; RESULT=1; }
[ $RESULT -eq 0 ] || exit 1

tail -1 "$WORK/test.log"
echo "모두 통과했습니다."
