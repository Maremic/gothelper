"""Hledání Clauda a jeho diagnostika (windows/ClaudeDiscovery.cs, GH-05).

Přeloží skutečný kód z aplikace: ve WSL a na Windows překladačem Windows (csc.exe), jinde přes .NET SDK. Nic nestahuje.
  1. Scan nad napodobenými výstupy WSL, Dockeru a Windows: co nabídne a co vysvětlí.
  2. Skript pro shell v opravdovém bash a sh nad připravenými domovy: rozbitý odkaz, pád, claude jen z .bashrc, bez Pythonu, bez přihlášení."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest

ROOT = Path(__file__).resolve().parents[1]
CSC = next((p for p in (Path("/mnt/c/Windows/Microsoft.NET/Framework64/v4.0.30319/csc.exe"),
                        Path(r"C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe")) if p.exists()), None)

PROGRAM = r'''
using System; using System.Collections.Generic; using System.Linq;
class Test {
    static int checks;
    static readonly string App=new string('a',64),Unsafe=new string('b',64),Web=new string('c',64),Bare=new string('d',64),Mute=new string('e',64);
    static string Out(string cli,string path,string python,string account) {
        return "vitej v distribuci\nABYSSA_CLI="+cli+"\nABYSSA_CESTA="+path+"\nABYSSA_PYTHON="+python+"\n"+(account.Length>0?"ABYSSA_UCET="+account+"\n":"");
    }
    static string Simulate(string tool,string args) {
        if(tool=="claude") return args=="--version"?"2.1.0":args=="auth --help"?"Usage: claude auth [options]":"{ \"loggedIn\": false, \"offered\": true, \"email\": \"tajne@example.com\" }";
        if(tool=="py") return null;
        if(tool=="python") return "Python 3.12.1";
        if(args=="--list --quiet") return "U\0b\0u\0n\0t\0u\0\r\nDebian\nStara\ndocker-desktop\n--bad\nname & bad";
        if(args.Contains("bad") || args.Contains("desktop")) throw new Exception("Invalid target");
        if(tool=="wsl" && !args.Contains(" -e bash -lc \"")) throw new Exception("Shell would expand the script: "+args);
        bool docker=tool=="docker" || args.Contains("docker --host");
        if(!docker) return args.StartsWith("-d Debian ")?Out("ok","/usr/bin/claude","Python 3.11.2","ano"):
            args.StartsWith("-d Ubuntu ")?Out("interaktivni","/home/user/.nvm/bin/claude","Python 3.12.3",""):null;
        if(!args.Contains(ClaudeDiscovery.Pipe) && !args.Contains(ClaudeDiscovery.Socket)) throw new Exception("Wrong socket");
        if(args.StartsWith("-d Stara ")) return ClaudeDiscovery.NoDocker+"\n";
        if(args.Contains("ps --no-trunc")) return App+" app\n"+Unsafe+" --unsafe\n"+Bare+" bare\n"+(args.StartsWith("-d Ubuntu ")?Web+" web\n"+Mute+" mute\n":"");
        checks++;
        if(args.Contains("exec "+App+" ")) return Out("ok","/usr/bin/claude","sh: python3: not found","");
        if(args.Contains("exec "+Web+" ")) return Out("domov","/root/.local/bin/claude","Python 3.6.9","ne");
        if(args.Contains("exec "+Bare+" ")) return Out("neni","","","");
        if(args.Contains("exec "+Mute+" ")) return null;
        throw new Exception("Unexpected command "+args);
    }
    static void Need(bool ok,string what) { if(!ok) throw new Exception(what); }
    static int Main(string[] argv) {
        if(argv.Length>0) { Console.Out.Write(ClaudeDiscovery.ProbeScript);return 0; }
        var notes=new List<string>();
        var rows=ClaudeDiscovery.Scan(Simulate,true,true,notes);
        string all=string.Join("\n",notes);
        Need(string.Join(",",rows.Select(r => r.Kind+":"+r.Distro+":"+r.Container))=="2::,0:Debian:,1::app,1:Ubuntu:web","Wrong selection "+string.Join(",",rows));
        Need(checks==4,"Containers checked "+checks);
        Need(rows[0].Python=="python","Windows without py must get the verified command");
        Need(notes.Contains("Windows: Claude funguje, ale výchozí účet není přihlášený, spusť claude a přihlas se."),"Windows login "+all);
        Need(!all.Contains("tajne"),"Account details leaked");
        Need(notes.Any(n => n.StartsWith("WSL · Ubuntu: claude funguje jen v ručně") && n.EndsWith("\tmkdir -p ~/.local/bin && ln -sf /home/user/.nvm/bin/claude ~/.local/bin/claude")),"Interactive "+all);
        Need(notes.Contains("WSL · Stara: neodpovědělo včas nebo nejde spustit."),"Silent distribution "+all);
        Need(!all.Contains("Debian:"),"Healthy distribution has nothing to report "+all);
        Need(!all.Contains("Docker (Stara)"),"Missing Docker is not a problem "+all);
        Need(notes.Contains("Docker · app (Windows): Claude funguje, ale chybí Python 3, bez něj konektor nepoběží."),"Missing Python "+all);
        Need(all.Contains("Python 3.6 je starý") && all.Contains("není v PATH"),"Old Python "+all);
        Need(notes.Contains("Docker (Windows): kontejnery bez Clauda: 1.") && notes.Contains("Docker (Ubuntu): neodpověděly nebo nemají příkaz sh: 1."),"Containers "+all);
        notes.Clear();
        Need(ClaudeDiscovery.Scan((f,a)=>null,false,false,notes).Count==0,"False positive");
        Need(notes.Any(n => n.StartsWith("Docker (Windows) neběží")),"Docker off");
        notes.Clear();
        Need(ClaudeDiscovery.Scan((f,a)=>null,true,true,notes).Count==0 && notes[0].StartsWith("Windows: claude se nepodařilo spustit"),"Broken Windows Claude must not be offered");
        Need(!ClaudeDiscovery.Problem("x",new ClaudeDiscovery.Probe { Cli="interaktivni",Path="/a;rm -rf /" }).Contains("\t"),"Unsafe path in a command");
        Need(!ClaudeDiscovery.ValidName("app\n") && !ClaudeDiscovery.ValidName("-x"),"Invalid name");
        Need(ClaudeDiscovery.PythonState("Python 3.8.0")=="" && ClaudeDiscovery.PythonState("Python 2.7.18")=="2.7" && ClaudeDiscovery.PythonState("")=="neni","Python version");
        Need(!ClaudeDiscovery.ProbeScript.Contains("\"") && !ClaudeDiscovery.ProbeScript.Contains("'"),"The script must not contain quotes");
        Console.WriteLine("DISCOVERY-OK");
        return 0;
    }
}
'''


def build(folder):
    """Vrátí příkaz, který spustí přeložený test."""
    source = (ROOT/"windows"/"ClaudeDiscovery.cs").read_text(encoding="utf-8")
    (folder/"Discovery.cs").write_text(source, encoding="utf-8-sig")
    (folder/"Program.cs").write_text(PROGRAM, encoding="utf-8-sig")
    if CSC:
        done = subprocess.run([str(CSC), "/nologo", "/out:test.exe", "Discovery.cs", "Program.cs"], cwd=folder, capture_output=True, timeout=90)
        assert done.returncode == 0, done.stdout.decode("utf-8", "replace")
        (folder/"test.exe").chmod(0o755)
        return [str(folder/"test.exe")]
    if not shutil.which("dotnet"):
        return None
    sdk = subprocess.check_output(["dotnet", "--version"], text=True).strip().split(".")[0]
    (folder/"NuGet.Config").write_text("<configuration><packageSources><clear/></packageSources></configuration>")
    (folder/"test.csproj").write_text(
        '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
        f'<TargetFramework>net{sdk}.0</TargetFramework></PropertyGroup></Project>')
    subprocess.run(["dotnet", "build", "-o", "out", "test.csproj"], cwd=folder, check=True, capture_output=True, timeout=120)
    return ["dotnet", str(folder/"out"/"test.dll")]


class Discovery(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        # Překladač Windows neumí psát do /tmp ve WSL bez cesty \\wsl$; relativní názvy ve složce mu stačí.
        cls.work = tempfile.TemporaryDirectory(ignore_cleanup_errors=True)
        cls.command = build(Path(cls.work.name))
        if cls.command is None and os.environ.get("CI"):
            raise AssertionError("V CI se test nesmí přeskočit: chybí csc.exe i .NET SDK")
        if cls.command is None:
            raise unittest.SkipTest("Requires csc.exe or a .NET SDK")

    @classmethod
    def tearDownClass(cls):
        cls.work.cleanup()

    def test_local_environments(self):
        done = subprocess.run(self.command, cwd=self.work.name, capture_output=True, timeout=60)
        self.assertIn(b"DISCOVERY-OK", done.stdout, (done.stdout+done.stderr).decode("utf-8", "replace"))

    @unittest.skipIf(os.name == "nt", "Needs a Linux shell")
    def test_shell_script(self):
        script = subprocess.run([*self.command, "script"], cwd=self.work.name, capture_output=True, timeout=60).stdout.decode()
        with tempfile.TemporaryDirectory() as temp:
            home = Path(temp)/"do mov"   # mezera v cestě
            local = home/".local"/"bin"
            other = home/"jinde"
            base = Path(temp)/"zaklad"   # PATH bez skutečného claude a python3 počítače, na kterém test běží
            for folder in (local, other, base):
                folder.mkdir(parents=True)
            for tool in ("bash", "sh", "timeout", "grep", "tail", "cat"):
                (base/tool).symlink_to(shutil.which(tool))
            fake = ('#!/bin/sh\ncase "$*" in --version) echo 2.1.0;; "auth --help") echo "Usage: claude auth [options]";;\n'
                    '"auth status") printf \'{\\n  "loggedIn": %s,\\n  "offered": true,\\n  "email": "tajne@example.com"\\n}\\n\';; *) echo ZADANI >> ~/zadani;; esac\n')

            def write(path, text):
                path.unlink(missing_ok=True)
                path.write_text(text)
                path.chmod(0o755)

            def probe(shell="bash", path=""):
                env = {"HOME": str(home), "PATH": (path+":" if path else "")+str(base)}
                # Prázdný vstup: když je vstupem socket, čte bash .bashrc i bez -i a test by měřil něco jiného.
                done = subprocess.run([str(base/shell), "-c", script], env=env, stdin=subprocess.DEVNULL, capture_output=True, text=True, timeout=30)
                self.assertNotIn("tajne", done.stdout)
                self.assertEqual(done.returncode, 0, done.stderr)
                return dict(line[7:].split("=", 1) for line in done.stdout.splitlines() if line.startswith("ABYSSA_"))

            for shell in ("bash", "sh"):
                with self.subTest(shell=shell):
                    for path in (*local.iterdir(), *other.iterdir(), home/".bashrc", base/"python3"):
                        path.unlink(missing_ok=True)
                    self.assertEqual(probe(shell)["CLI"], "neni")
                    self.assertNotIn("Python 3", probe(shell)["PYTHON"])
                    write(base/"python3", "#!/bin/sh\necho Python 3.12.3\n")
                    write(other/"claude", fake % "true")
                    self.assertEqual(probe(shell, str(other)), {"CLI": "ok", "CESTA": str(other/"claude"), "PYTHON": "Python 3.12.3", "UCET": "ano"})
                    # Jen v ručně otevřeném terminálu: .bashrc přidá složku do PATH (tak to dělá nvm).
                    (home/".bashrc").write_text('PATH="$HOME/jinde:$PATH"\n')
                    self.assertEqual(probe(shell)["CLI"], "interaktivni")
                    self.assertEqual(probe(shell)["CESTA"], str(other/"claude"))
                    write(local/"claude", fake % "false")
                    self.assertEqual((probe(shell)["CLI"], probe(shell)["UCET"]), ("domov", "ne"))
                    # Starý Claude bez příkazu auth: přihlášení se nezjistí a nic se mu nepošle jako zadání.
                    write(local/"claude", '#!/bin/sh\ncase "$*" in --version) echo 1.0;; *--help) echo "Usage: claude [prompt]";; *) echo x >> ~/zadani;; esac\n')
                    self.assertNotIn("UCET", probe(shell))
                    self.assertFalse((home/"zadani").exists())
                    write(local/"claude", "#!/bin/sh\nexit 1\n")
                    self.assertEqual(probe(shell)["CLI"], "pada")
                    (local/"claude").chmod(0o644)
                    self.assertEqual(probe(shell)["CLI"], "rozbity")
                    (local/"claude").unlink()
                    (local/"claude").symlink_to(home/"smazana-verze")
                    self.assertEqual(probe(shell)["CLI"], "rozbity")
                    # Rozbitý odkaz jinde v PATH.
                    (local/"claude").unlink()
                    write(other/"claude", "")
                    (other/"claude").unlink()
                    (other/"claude").symlink_to(home/"smazana-verze")
                    self.assertEqual(probe(shell, str(other))["CESTA"], str(other/"claude"))


if __name__ == "__main__":
    unittest.main()
