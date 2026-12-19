"""Gives every rework calculator a key made from the code it's built from: the fork's newest commit
(for osu!'s own branch, only its catch pp code) and this repo's part. The app looks calculators up
by key, so players only download one again when it really changed, and the release workflow only
builds keys it hasn't built yet.

Writes src/CatchLive/rework-keys.txt (built into the app) and prints the workflow's build matrix."""
import hashlib, json, pathlib, re, subprocess, tempfile

root = pathlib.Path(__file__).resolve().parent.parent
app = root / "src" / "CatchLive"

def text(path):
    return path.read_text(encoding="utf-8").replace("\r\n", "\n")

# The calculators share the app's other libraries, so a new osu! version means new calculators too.
packages = "\n".join(re.findall(r"<PackageReference .*", text(app / "CatchLive.csproj")))
shared = "\n".join([text(app / "PpEngine.cs"), text(root / "src/Rework/ReworkEntry.cs"), text(root / "src/Rework/Rework.csproj"), packages])

# osu!'s own branch changes daily for every game mode, so its key comes from only the code catch pp uses.
official = "https://github.com/ppy/osu"
catch_code = [
    *(f"osu.Game.Rulesets.Catch/{p}" for p in ("Beatmaps", "Difficulty", "Mods", "Objects", "UI/Catcher.cs")),
    *(f"osu.Game/{p}" for p in ("Rulesets/Difficulty", "Rulesets/Objects", "Beatmaps/ControlPoints", "Beatmaps/Formats")),
]

def catch_version(repo, commit):
    """Git's own hashes of those folders, without downloading the files in them."""
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as folder:
        def git(*args):
            return subprocess.run(["git", "-C", folder, *args], check=True, capture_output=True, text=True).stdout
        git("init", "-q")
        git("remote", "add", "origin", repo)
        git("fetch", "-q", "--depth", "1", "--filter=blob:none", "origin", commit)
        return git("rev-parse", *(f"{commit}:{path}" for path in catch_code))

matrix = []
for id, repo, branch in re.findall(r'new\("([\w-]+)", .*?"(https://[^"]+)", "([^"]+)"', text(app / "Reworks.cs")):
    ref = branch if branch.startswith("refs/") else f"refs/heads/{branch}"
    commit = subprocess.run(["git", "ls-remote", repo, ref], capture_output=True, text=True).stdout[:40]
    # A branch that's gone: only that rework's build fails, the rest of the release goes on.
    code = catch_version(repo, commit) if repo == official and commit else commit
    key = hashlib.sha256((code + shared).encode()).hexdigest()[:12]
    matrix.append({"id": id, "repo": repo, "commit": commit or "missing", "key": key})

(app / "rework-keys.txt").write_text("".join(f"{m['id']} {m['key']}\n" for m in matrix), encoding="utf-8")
print(json.dumps({"include": matrix}))
