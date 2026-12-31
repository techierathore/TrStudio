"""Asks the TrStudio helper's settings (called by install.sh) and writes them; also tells Comfy Desktop how ComfyUI listens."""
import ipaddress, json, os, re, secrets, subprocess, sys
path, repo = sys.argv[1], sys.argv[2]
old = json.load(open(path)) if os.path.exists(path) else {}

def ask(question, suggestion):
    shown = ", ".join(suggestion) if isinstance(suggestion, list) else str(suggestion)
    a = input("%s\n  [%s]: " % (question, shown)).strip()
    if not a:
        return suggestion
    return [x.strip() for x in a.split(",") if x.strip()] if isinstance(suggestion, list) else a

# This machine's own IPv4 addresses, read now (ifconfig), never written into the program.
own = []
for line in subprocess.run(["ifconfig"], capture_output=True, text=True).stdout.splitlines():
    m = re.match(r"\s*inet (\d+\.\d+\.\d+\.\d+) netmask (0x[0-9a-f]+)", line)
    if m:
        ip = ipaddress.ip_address(m.group(1))
        if not ip.is_loopback and not ip.is_link_local:
            prefix = bin(int(m.group(2), 16)).count("1")
            own.append((str(ip), str(ipaddress.ip_network("%s/%d" % (ip, prefix), strict=False))))
import socket
loop = [socket.gethostbyname("localhost")]  # this machine's own loopback, as the system names it

print("\nTrStudio helper set-up. Enter takes the suggestion in [ ]; several values are separated by commas.\n")
listen = ask("Addresses the helper listens on (this machine's addresses on the networks TrStudio will come from)",
             old.get("listen") or [a for a, _ in own] + loop)
port = int(ask("Port", old.get("port") or 8192))
allow = ask("Networks the helper answers (a machine outside these is refused)", old.get("allow") or [n for _, n in own] + [loop[0] + "/32"])
for n in allow:
    ipaddress.ip_network(n, strict=False)

# The ComfyUI models folder: Comfy Desktop's own model-paths file when there is one.
models = old.get("comfyModels") if old.get("comfyModels") and os.path.isdir(os.path.expanduser(old["comfyModels"])) else ""
if not models:
    base = os.path.expanduser("~/Library/Application Support/Comfy Desktop/instance-model-paths")
    if os.path.isdir(base):
        for f in sorted(os.listdir(base)):
            m = re.search(r"^\s*base_path:\s*'([^']+)'", open(os.path.join(base, f)).read(), re.M)  # not the commented example
            if m: models = m.group(1); break
models = ask("ComfyUI's models folder (models you download from TrStudio go here)", models or os.path.expanduser("~/ComfyUI/models"))
voice = ask("Where the Local voice answers on this machine", old.get("voice") or "http://localhost:8190")
check = ask("Where the speech check answers on this machine", old.get("speechCheck") or "http://localhost:8191")
comfy_listen = ask("Addresses ComfyUI itself listens on (ComfyUI has NO password: anyone on these networks can use it)",
                   old.get("comfyListen") or [loop[0]] + [a for a, _ in own])

s = {"listen": listen, "port": port, "allow": allow, "key": old.get("key") or secrets.token_urlsafe(32),
     "comfyModels": models, "voice": voice, "speechCheck": check,
     "comfyListen": comfy_listen, "work": old.get("work") or os.path.join(os.path.dirname(path), "work")}
with open(path, "w") as f:
    json.dump(s, f, indent=2)
os.chmod(path, 0o600)

# Tell Comfy Desktop how ComfyUI listens: its launch arguments get --listen with the addresses above.
inst = os.path.expanduser("~/Library/Application Support/Comfy Desktop/installations.json")
if os.path.exists(inst):
    d = json.load(open(inst))
    for i in d:
        args = re.sub(r"\s*--listen\s+\S+", "", i.get("launchArgs") or "").strip()
        i["launchArgs"] = (args + " --listen " + ",".join(comfy_listen)).strip()
    json.dump(d, open(inst, "w"), indent=2)
    print("\nComfy Desktop will start ComfyUI listening on %s. Quit and reopen Comfy Desktop for this to take effect." % ", ".join(comfy_listen))
else:
    print("\nNo Comfy Desktop found. Start ComfyUI with:  --listen %s" % ",".join(comfy_listen))
print("Settings written to %s" % path)
