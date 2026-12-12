"""Gives every rework calculator a key made from the code it's built from: the fork's newest commit
and this repo's part. The app looks calculators up by key, so players only download one again when it
really changed, and the release workflow only builds keys it hasn't built yet.

Writes src/CatchLive/rework-keys.txt (built into the app) and prints the workflow's build matrix."""
import hashlib, json, pathlib, re, subprocess

root = pathlib.Path(__file__).resolve().parent.parent
app = root / "src" / "CatchLive"

def text(path):
    return path.read_text(encoding="utf-8").replace("\r\n", "\n")

# The calculators share the app's other libraries, so a new osu! version means new calculators too.
packages = "\n".join(re.findall(r"<PackageReference .*", text(app / "CatchLive.csproj")))
shared = "\n".join([text(app / "PpEngine.cs"), text(root / "src/Rework/ReworkEntry.cs"), text(root / "src/Rework/Rework.csproj"), packages])

matrix = []
for id, repo, branch in re.findall(r'new\("([\w-]+)", .*?"(https://[^"]+)", "([^"]+)"', text(app / "Reworks.cs")):
    commit = subprocess.run(["git", "ls-remote", repo, f"refs/heads/{branch}"], capture_output=True, text=True).stdout[:40]
    # A branch that's gone: only that rework's build fails, the rest of the release goes on.
    key = hashlib.sha256((commit + shared).encode()).hexdigest()[:12]
    matrix.append({"id": id, "repo": repo, "commit": commit or "missing", "key": key})

(app / "rework-keys.txt").write_text("".join(f"{m['id']} {m['key']}\n" for m in matrix), encoding="utf-8")
print(json.dumps({"include": matrix}))
