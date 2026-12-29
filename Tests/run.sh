#!/usr/bin/env bash
# Builds once and runs the test groups side by side. Usage: Tests/run.sh [group...]
cd "$(dirname "$0")/.." || exit 2
log=$(dotnet build Tests/WorldStudio.Tests -v q --nologo 2>&1) || { echo "$log" | grep -E "error" | sort -u; exit 1; }
all="PipelineTests SeedSweepTests ValidatorNegativeTests|CubeTests|AlgorithmTests HostTests AgentTests|AdapterTests|LookTests|VegetationTests TerrainTests VoxelTests TilemapTests"
[ $# -gt 0 ] && all="$*"
out=$(mktemp -d); trap 'rm -rf "$out"' EXIT; i=0
for g in $all; do i=$((i+1)); f=$(echo "$g" | sed 's/|/|FullyQualifiedName~/g'); ( timeout 280 dotnet test Tests/WorldStudio.Tests --no-build --nologo --logger "console;verbosity=normal" --filter "FullyQualifiedName~$f" > "$out/$i.txt" 2>&1; echo $? > "$out/$i.code" ) & done; wait
code=0
for f in "$out"/*.txt; do c=$(cat "${f%.txt}.code"); n=$(grep -acE "^ +(통과|Passed) WorldStudio" "$f"); echo "exit $c, passed $n: $(grep -aoE "WorldStudio\.Tests\.[A-Za-z]+" "$f" | sort -u | tr '\n' ' ')"; if [ "$c" != 0 ]; then code=1; grep -aE "\[FAIL\]|Error Message|오류 메시지|Assert|Expected|Actual|^ +[0-9]+: |: [0-9]+/[0-9]+" "$f" | cut -c1-300 | head -${LINES_PER_GROUP:-30}; fi; done
exit $code
