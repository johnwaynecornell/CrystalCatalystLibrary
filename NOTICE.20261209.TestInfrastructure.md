# NewAge testing infrastructure upgrade · December 9, 2026

When upgrading an existing workspace, synchronize the repositories and refresh workspace configuration before building. JWCEssentials supplies the shared CMake includes and Bash tooling. Git updates the source checkout while installed copies under the workspace's `bin` still need to be refreshed.

From an entered NewAge workspace, run the block below. It checks the dependency-sorted inventory, asks before updating feature branches, and fetches before fast-forwarding checked-out branches. It reports untracked files and stops for changes to tracked files or paths Git would overwrite. It prints each successful synchronization and stops on a synchronization or configuration failure.

```bash
(
set -euo pipefail
fail() { printf 'ERROR: %s\n' "$*" >&2; exit 1; }

: "${NewAge:?Enter a configured NewAge workspace first}"
source_tools="$NewAge/JWCEssentials/Bash"
records=$("$source_tools/newage_dep_sort.sh") || fail "Dependency sorting failed"
[[ -n "$records" ]] || fail "Workspace inventory is empty"

repo_path() {
    local name="${1%%|*}" root
    [[ -n "$name" && -d "$NewAge/$name" ]] || fail "Missing repository: $name"
    root=$(git -C "$NewAge/$name" rev-parse --show-prefix) &&
        [[ -z "$root" ]] || fail "Expected a Git checkout at $NewAge/$name"
    printf '%s\n' "$NewAge/$name"
}

inspect() {
    local state untracked
    branch=$(git -C "$1" symbolic-ref --quiet --short HEAD) || fail "Detached HEAD: $1"
    state=$(git -C "$1" status --porcelain --untracked-files=no) || fail "Cannot inspect $1"
    [[ -z "$state" ]] || fail "Tracked changes in working tree: $1"
    untracked=$(git -C "$1" ls-files --others --exclude-standard --directory) ||
        fail "Cannot inspect untracked files: $1"
    if [[ -n "$untracked" ]]; then
        printf 'Untracked paths in %s:\n%s\n' "$1" "$untracked" >&2
    fi
    upstream=$(git -C "$1" rev-parse --symbolic-full-name '@{upstream}') ||
        fail "Missing upstream: $1 ($branch)"
}

repos=()
branches=()
upstreams=()
while IFS= read -r record; do
    repo=$(repo_path "$record") || exit 1
    inspect "$repo"
    printf '%s [%s] tracks %s\n' "$repo" "$branch" "$upstream"
    repos+=("$repo")
    branches+=("$branch")
    upstreams+=("$upstream")
done <<< "$records"

for i in "${!repos[@]}"; do
    if [[ "${branches[i]}" != main ]]; then
        [[ -t 0 ]] || fail "Branch confirmation requires a terminal: ${repos[i]}"
        read -r -p "Update ${repos[i]} on ${branches[i]}? [y/N] " answer || exit 1
        [[ "$answer" == y || "$answer" == Y ]] || fail "Synchronization declined"
    fi
done

# Fetch and check all tracked histories before changing any working tree.
heads=()
targets=()
for i in "${!repos[@]}"; do
    repo=${repos[i]}
    remote=$(git -C "$repo" config --get "branch.${branches[i]}.remote") ||
        fail "Missing upstream remote: $repo"
    git -C "$repo" fetch --prune -- "$remote" || fail "Fetch failed: $repo"
    head=$(git -C "$repo" rev-parse HEAD)
    target=$(git -C "$repo" rev-parse --verify "${upstreams[i]}^{commit}") ||
        fail "Upstream disappeared: $repo"
    if git -C "$repo" merge-base --is-ancestor "$head" "$target"; then
        :
    elif git -C "$repo" merge-base --is-ancestor "$target" "$head"; then
        printf 'Preserving local commits ahead of upstream: %s\n' "$repo"
        target=$head
    else
        fail "Diverged history: $repo"
    fi
    heads+=("$head")
    targets+=("$target")
done

for i in "${!repos[@]}"; do
    repo=${repos[i]}
    inspect "$repo"
    [[ "$branch" == "${branches[i]}" && "$upstream" == "${upstreams[i]}" &&
        "$(git -C "$repo" rev-parse HEAD)" == "${heads[i]}" ]] ||
        fail "Checkout changed during synchronization: $repo"
    # Complete the pull using the exact commit checked during preflight.
    if [[ "${heads[i]}" != "${targets[i]}" ]]; then
        git -C "$repo" merge --ff-only --no-autostash --no-overwrite-ignore "${targets[i]}" ||
            fail "Fast-forward failed: $repo. See the preceding synchronization results."
    fi
    printf 'Synchronized: %s\n' "$repo"
done

records=$("$source_tools/newage_dep_sort.sh") || fail "Updated dependency sorting failed"
while IFS= read -r record; do
    repo=$(repo_path "$record") || exit 1
    for synced in "${repos[@]}"; do
        [[ "$repo" == "$synced" ]] && break
    done
    [[ "$repo" == "$synced" ]] || fail "New dependency needs synchronization: $repo"
done <<< "$records"

bash "$source_tools/newage_all_configure.sh" || fail "Configuration failed"
printf '%s\n' 'Configuration complete.'
bash "$NewAge/bin/newage_all_build_coordinated.sh" Debug || fail "Coordinated build failed"
printf '%s\n' 'Coordinated build complete.'
)
```

## After the upgrade

Use `newage_refresh.sh` for future sync-only updates, or `newage_panic.sh Release` to synchronize, configure, and build. Both commands accept `--dry-run` to inspect local checkout state.

From the repository root, use `./test-native` and `./test-managed` for the registered suites.
Add `--list` for discovery or `--json` for a structured report. Run `newage_test_invoke.sh coordinated all` to test the workspace after building. Managed tests use existing binaries unless you pass `--build`. The test commands require Python 3.9 or later.

[NewAge testing guide](https://github.com/johnwaynecornell/JWCEssentials/blob/main/docs/NewAge-Testing.md)
