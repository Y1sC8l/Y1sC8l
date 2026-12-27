#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
python3 -m venv .venv31
V="$PWD/.venv31/bin/python"
"$V" -m pip install --disable-pip-version-check -q 'numpy==1.26.4' 'onnx==1.16.2' 'pillow==11.3.0' 'openpyxl==3.1.5' 'playwright==1.56.0'
"$V" -u ocr31/prepare.py
if ! fc-list :lang=zh | grep -q 'NotoSansCJK'; then
  if ! sudo -n apt-get -q -y --no-install-recommends install fonts-noto-cjk fonts-wqy-zenhei; then
    sudo -n apt-get update -qq
    sudo -n apt-get -q -y --no-install-recommends install fonts-noto-cjk fonts-wqy-zenhei
  fi
fi
fc-match -f '%{file}\n' 'Noto Sans CJK SC'
fc-match -f '%{file}\n' 'WenQuanYi Zen Hei'
if [[ -f ocr31/validate.py && -f ocr31/template.html ]]; then
  mkdir -p report
  if sudo -n unshare --net -- /usr/bin/true; then
    sudo -n unshare --net -- bash -c 'set -eu
    ip link set dev lo up
    exec runuser -u "$1" -- env HOME="$2" LANG=C.UTF-8 OFFLINE_NET=namespace "$3" -u ocr31/validate.py' _ "$(id -un)" "$HOME" "$V"
  else
    OFFLINE_NET=browser "$V" -u ocr31/validate.py
  fi
fi
