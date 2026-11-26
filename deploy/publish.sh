#!/usr/bin/env bash
# Publie l'application (dépendante du framework, linux-x64) dans le dossier donné.
# Usage : deploy/publish.sh [dossier-de-sortie]   (défaut : /opt/budget-foyer)
set -euo pipefail

cd "$(dirname "$0")/.."
dotnet publish src/BudgetFoyer.Web -c Release -r linux-x64 --self-contained false -o "${1:-/opt/budget-foyer}"
