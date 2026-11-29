#!/usr/bin/env bash
# Makes the public Game Off repo: the files tracked here, as ONE commit with no history, in a new folder.
#
#   Tools/Repo/export_public.sh ~/UnityProjects/GraveyardShift-public
#
# - Leaves out Art/ (the raw PixelLab and ElevenLabs candidates; the game uses only what's in Assets/).
# - Leaves out the working notes: CLAUDE.md, docs/CHANGELOG.md (the history), docs/review/ (review pages)
#   and docs/third-party-assets.md (the private vendor repos). The public docs are README.md, CREDITS.md,
#   docs/DESIGN.md and docs/ART_STYLE.md, which describe the game as it is.
# - Puts Tools/Repo/CLAUDE.public.md in as the public CLAUDE.md (short notes for working on it with Claude Code).
# - Leaves out every audio file (ElevenLabs terms: no standalone sound, voice or music files), keeping
#   their .meta files so the references in the sound assets survive.
# - Bought assets are never tracked here (.gitignore), so they can't come along.
# - Commits as the GitHub noreply address, never the private email of this repo's history.
# - Adds no remote and pushes nothing: the printed steps do that, by hand.
#
# Stops if tracked files have uncommitted changes (ALLOW_DIRTY=1 to export them anyway, for a test)
# or if README.md still has a placeholder such as [ITCH PAGE URL] (ALLOW_PLACEHOLDERS=1 to go on).
# LICENSE (GPL-3.0) covers the code only; README.md says the art and audio are all rights reserved.
set -euo pipefail

NOREPLY_EMAIL="${NOREPLY_EMAIL:-11281635+tsemela@users.noreply.github.com}"
EXCLUDE=("Art/" "CLAUDE.md" "Tools/Repo/CLAUDE.public.md" "docs/CHANGELOG.md" "docs/review/" "docs/third-party-assets.md")
EXCLUDE_GLOBS=("**/*.mp3" "**/*.ogg" "**/*.wav")

target="${1:?usage: $0 <new folder for the public repo>}"
src="$(git -C "$(dirname "$0")" rev-parse --show-toplevel)"
cd "$src"

command -v git-lfs >/dev/null || { echo "git-lfs isn't installed." >&2; exit 1; }
command -v rsync >/dev/null || { echo "rsync isn't installed." >&2; exit 1; }

if [ -e "$target" ] && [ -n "$(ls -A "$target" 2>/dev/null)" ]; then
    echo "$target exists and isn't empty." >&2; exit 1
fi
case "$(realpath -m "$target")/" in
    "$src"/*) echo "The target must be outside this project." >&2; exit 1 ;;
esac

if [ -n "$(git status --porcelain --untracked-files=no)" ] && [ "${ALLOW_DIRTY:-0}" != 1 ]; then
    echo "Tracked files have uncommitted changes; commit them first (or ALLOW_DIRTY=1 for a test)." >&2
    git status --short --untracked-files=no >&2; exit 1
fi

if grep -nE '\[(ITCH PAGE URL|GITHUB REPO URL)\]' README.md && [ "${ALLOW_PLACEHOLDERS:-0}" != 1 ]; then
    echo "README.md still has the placeholders above (ALLOW_PLACEHOLDERS=1 to export anyway)." >&2; exit 1
fi

pathspec=(-- .)
for e in "${EXCLUDE[@]}"; do pathspec+=(":(exclude)$e"); done
for g in "${EXCLUDE_GLOBS[@]}"; do pathspec+=(":(exclude,glob)$g"); done

# Every LFS file must be checked out in full, not as a pointer.
pointers="$(git lfs ls-files "${pathspec[@]}" 2>/dev/null | awk '$2 == "-"' || true)"
if [ -n "$pointers" ]; then
    echo "These LFS files are only pointers here; run 'git lfs pull' first:" >&2; echo "$pointers" >&2; exit 1
fi

version="$(sed -n 's/^  bundleVersion: //p' ProjectSettings/ProjectSettings.asset)"
name="$(git config user.name)"

mkdir -p "$target"
git ls-files -z "${pathspec[@]}" | rsync -a --from0 --files-from=- ./ "$target/"
cp Tools/Repo/CLAUDE.public.md "$target/CLAUDE.md"

cd "$target"
git init -q -b main
git config user.name "$name"
git config user.email "$NOREPLY_EMAIL"
git lfs install --local >/dev/null
git add -A
GIT_AUTHOR_EMAIL="$NOREPLY_EMAIL" GIT_COMMITTER_EMAIL="$NOREPLY_EMAIL" git commit -q -F - <<EOF
Extraterrestrials: Graveyard Shift $version

A GitHub Game Off 2026 entry, made in November 2026. This is the source as one commit.
EOF

files="$(git ls-files | wc -l)"
lfs="$(git lfs ls-files | wc -l)"
size="$(du -sh . | cut -f1)"
echo
audio="$(git ls-files | grep -ciE '\.(mp3|ogg|wav)$' || true)"
echo "Done: $target, one commit, $files files ($lfs in LFS, $audio audio files), $size."
echo "Author: $(git log -1 --format='%an <%ae>')"
echo
echo "Next, by hand:"
echo "  cd $target"
echo "  gh repo create <name> --private --source . --push     (or add a remote and: git push -u origin main)"
echo "  then make it public on GitHub when you're ready."
