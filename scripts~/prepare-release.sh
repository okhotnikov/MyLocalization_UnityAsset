#!/usr/bin/env bash

set -euo pipefail

usage() {
  cat <<'USAGE'
Usage: ./scripts~/prepare-release.sh <version|major|minor|patch>

Examples:
  ./scripts~/prepare-release.sh patch
  ./scripts~/prepare-release.sh 0.2.0
  ./scripts~/prepare-release.sh v1.0.0

The script updates package.json, creates a release commit, and creates the
matching annotated tag. It does not push anything to GitHub.
USAGE
}

if [[ $# -ne 1 ]]; then
  usage >&2
  exit 2
fi

version_request="${1#v}"

if [[ ! "${version_request}" =~ ^(major|minor|patch|[0-9]+\.[0-9]+\.[0-9]+(-[0-9A-Za-z]+([.-][0-9A-Za-z]+)*)?)$ ]]; then
  echo "Error: '${1}' is not a supported version or version increment." >&2
  usage >&2
  exit 2
fi

repository_root="$(git rev-parse --show-toplevel 2>/dev/null)" || {
  echo "Error: run this script inside the package Git repository." >&2
  exit 1
}
cd "${repository_root}"

current_branch="$(git branch --show-current)"
if [[ "${current_branch}" != "main" ]]; then
  echo "Error: releases must be prepared from 'main' (current branch: '${current_branch:-detached HEAD}')." >&2
  exit 1
fi

if ! git diff --quiet || ! git diff --cached --quiet || [[ -n "$(git ls-files --others --exclude-standard)" ]]; then
  echo "Error: the working tree must be clean before preparing a release." >&2
  git status --short >&2
  exit 1
fi

if git remote get-url origin >/dev/null 2>&1; then
  git fetch --quiet --tags origin
fi

npm version "${version_request}" --tag-version-prefix=v --message "chore(release): %s"

package_version="$(node --print "require('./package.json').version")"
tag_name="v${package_version}"

if ! git show-ref --verify --quiet "refs/tags/${tag_name}"; then
  echo "Error: npm did not create the expected tag '${tag_name}'." >&2
  exit 1
fi

echo
echo "Prepared ${tag_name}. Review the commit and tag, then publish both with:"
echo "  git push origin main ${tag_name}"
