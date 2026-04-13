#!/usr/bin/env bash
set -Eeuo pipefail

# Debian 12 one-click cpio format test script.
# It creates fixtures, packs archives in all supported formats,
# lists them, runs CRC verification, extracts, and compares content.

ROOT_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"

CPIO_BIN="${1:-}"
if [[ -z "${CPIO_BIN}" ]]; then
  if [[ -x "${ROOT_DIR}/src/cpio" ]]; then
    CPIO_BIN="${ROOT_DIR}/src/cpio"
  elif command -v cpio >/dev/null 2>&1; then
    CPIO_BIN="cpio"
  else
    echo "ERROR: cpio binary not found."
    echo "Build first (./configure ; make) or pass path:"
    echo "  bash scripts/cpio-oneclick-test.sh /path/to/cpio"
    exit 1
  fi
fi

if ! command -v find >/dev/null 2>&1; then
  echo "ERROR: find is required."
  exit 1
fi

if ! command -v sha256sum >/dev/null 2>&1; then
  echo "ERROR: sha256sum is required (coreutils)."
  exit 1
fi

FORMATS=(bin odc newc crc tar ustar hpbin hpodc)
WORK_DIR="${ROOT_DIR}/_cpio_test"
FIX_DIR="${WORK_DIR}/fixtures"
ARC_DIR="${WORK_DIR}/archives"
EXT_DIR="${WORK_DIR}/extract"

echo "[1/6] Reset test workspace: ${WORK_DIR}"
rm -rf "${WORK_DIR}"
mkdir -p "${FIX_DIR}/dirA" "${ARC_DIR}" "${EXT_DIR}"

echo "[2/6] Create fixtures"
printf 'hello cpio\n' > "${FIX_DIR}/hello.txt"
: > "${FIX_DIR}/dirA/empty.txt"
head -c 64 /dev/urandom > "${FIX_DIR}/bin.dat"
mkdir -p "${FIX_DIR}/dirB/sub"
printf 'nested\n' > "${FIX_DIR}/dirB/sub/nested.txt"
printf 'space file\n' > "${FIX_DIR}/name with space.txt"
ln "${FIX_DIR}/hello.txt" "${FIX_DIR}/hello.hardlink" 2>/dev/null || true
ln -s "hello.txt" "${FIX_DIR}/hello.symlink" 2>/dev/null || true

# Build a baseline manifest of regular files for later comparison.
(
  cd "${FIX_DIR}"
  find . -type f -print0 | sort -z | xargs -0 sha256sum
) > "${WORK_DIR}/baseline.sha256"

echo "[3/6] Generate archives"
for f in "${FORMATS[@]}"; do
  (
    cd "${FIX_DIR}"
    find . -print | "${CPIO_BIN}" -o -H "${f}" -F "${ARC_DIR}/${f}.cpio" >/dev/null
  )
  echo "  created ${ARC_DIR}/${f}.cpio"
done

echo "[4/6] List archive contents"
for f in "${FORMATS[@]}"; do
  echo "===== ${f} ====="
  "${CPIO_BIN}" -itv -F "${ARC_DIR}/${f}.cpio" || {
    echo "ERROR: listing failed for format ${f}"
    exit 1
  }
done

echo "[5/6] CRC verify (crc format only)"
"${CPIO_BIN}" -it --only-verify-crc -F "${ARC_DIR}/crc.cpio" >/dev/null

echo "[6/6] Extract and compare regular files"
for f in "${FORMATS[@]}"; do
  out="${EXT_DIR}/${f}"
  mkdir -p "${out}"
  (
    cd "${out}"
    "${CPIO_BIN}" -idmu -F "${ARC_DIR}/${f}.cpio" >/dev/null
  )

  (
    cd "${out}"
    find . -type f -print0 | sort -z | xargs -0 sha256sum
  ) > "${WORK_DIR}/${f}.sha256"

  if diff -u "${WORK_DIR}/baseline.sha256" "${WORK_DIR}/${f}.sha256" >/dev/null; then
    echo "  [OK] ${f}: regular file payload matches"
  else
    echo "  [WARN] ${f}: regular file payload differs"
    diff -u "${WORK_DIR}/baseline.sha256" "${WORK_DIR}/${f}.sha256" || true
  fi
done

echo "Done."
echo "Artifacts:"
echo "  fixtures: ${FIX_DIR}"
echo "  archives: ${ARC_DIR}"
echo "  extract:  ${EXT_DIR}"
