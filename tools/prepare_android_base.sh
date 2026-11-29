#!/usr/bin/env bash
# Materialize a local, disposable checkout of the exact vendored Git tree.
# No network, no upstream credentials, no execution of upstream scripts.
set -euo pipefail
kit="${1:?kit path required}"
dest="${2:?destination required}"
test ! -e "$dest"
tree="$(git -C "$kit" rev-parse HEAD:vendor/playcaption)"
test "$tree" = "1adb6b336bc5c22122844e9c26af3783d4344ecf"
snapshot="$(printf 'Verified local Android base 633a847400b6c4bac1e7f034463e7847a53a9590\n' | git -C "$kit" -c user.name=GameLingo -c user.email=build@gamelingo.invalid commit-tree "$tree")"
mkdir -p "$(dirname "$dest")"
dest="$(cd "$(dirname "$dest")" && pwd)/$(basename "$dest")"
git -C "$kit" worktree add --detach "$dest" "$snapshot"
test "$(git -C "$dest" rev-parse 'HEAD^{tree}')" = "$tree"
