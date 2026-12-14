#!/usr/bin/env bash
# Gera o instalador do Windows (.exe) aqui no Linux, sem precisar de Windows.
# Uso: npm run instalador
set -euo pipefail
cd "$(dirname "$0")/.."

# Rust, Node e cargo-xwin na versão do projeto (mise.toml), na frente dos do sistema.
eval "$(mise env -s bash)"

if ! command -v makensis >/dev/null; then
  echo "Falta o NSIS, que monta o instalador. Instale com: yay -S nsis" >&2
  exit 1
fi

# O pacote `nsis` do AUR só traz os stubs de 64 bits; o instalador do Tauri usa os de
# 32 bits (x86-unicode), que vêm da distribuição oficial. Ver README.
if [ ! -e /usr/share/nsis/Stubs/zlib-x86-unicode ] || [ ! -d /usr/share/nsis/Plugins/x86-unicode ]; then
  echo "Faltam os stubs x86-unicode do NSIS em /usr/share/nsis. Veja \"Instalador do Windows\" no README." >&2
  exit 1
fi

# Sem CI: nada de instalador com teste quebrado.
echo "Checando tipos da interface e rodando os testes do núcleo..."
npm run --silent check
(cd src-tauri && cargo test -p nucleo --quiet)

npx tauri build --runner cargo-xwin --target x86_64-pc-windows-msvc --bundles nsis

versao=$(node -p "require('./package.json').version")
origem=$(ls src-tauri/target/x86_64-pc-windows-msvc/release/bundle/nsis/*_"${versao}"_x64-setup.exe)
mkdir -p instaladores
destino="instaladores/AcaiEstoque-${versao}-instalador.exe"
cp "$origem" "$destino"

echo
echo "Instalador pronto: $PWD/$destino ($(du -h "$destino" | cut -f1))"
