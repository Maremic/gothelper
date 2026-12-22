"""Run the actual C# discovery logic with simulated WSL and Docker outputs, offline."""
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest


class Discovery(unittest.TestCase):
    @unittest.skipUnless(shutil.which("dotnet"), "Requires a .NET SDK")
    def test_local_environments(self):
        sdk = subprocess.check_output(["dotnet", "--version"], text=True).strip().split(".")[0]
        if int(sdk)<6:
            self.skipTest("Requires .NET 6+")
        src = (Path(__file__).resolve().parents[1]/"windows"/"Profile.cs").read_text(encoding="utf-8")
        with tempfile.TemporaryDirectory() as work:
            folder = Path(work)
            (folder/"NuGet.Config").write_text("<configuration><packageSources><clear/></packageSources></configuration>")
            (folder/"test.csproj").write_text(
                '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
                f'<TargetFramework>net{sdk}.0</TargetFramework></PropertyGroup></Project>')
            (folder/"Program.cs").write_text(
                "using System; using System.Collections.Generic; using System.Linq; using System.IO;\n"+
                src[src.index("internal static class ClaudeDiscovery {"):]+r'''
class Test {
    static int checks;
    static string Simulate(string file,string args) {
        if(args=="--list --quiet") return "U\0b\0u\0n\0t\0u\0\r\nDebian\ndocker-desktop\n--bad\nname & bad";
        if(args.Contains("bad") || args.Contains("desktop")) throw new Exception("Invalid target");
        if(args.Contains("bash -lc")) return args.StartsWith("-d Debian ") ? "ABYSSA_CLI\n" : null;
        if(!args.Contains(ClaudeDiscovery.Pipe) && !args.Contains(ClaudeDiscovery.Socket)) throw new Exception("Wrong socket");
        string id=new string('a',64);
        if(args.Contains("ps --no-trunc")) return id+" app\n"+new string('b',64)+" --unsafe\n"+
            (args.StartsWith("-d Ubuntu ")?new string('c',64)+" web\n":"");
        if(args.Contains("exec ")) {
            checks++;
            if(args.Contains("exec "+id+" ")) return "ABYSSA_CLI";
            if(args.Contains("exec "+new string('c',64)+" ")) return "ABYSSA_CLI";
        }
        throw new Exception("Unexpected command "+args);
    }
    static void Main() {
        var notes=new List<string>();
        var rows=ClaudeDiscovery.Scan(Simulate,true,notes);
        if(rows.Count!=4 || checks!=2 || rows[0].Kind!=2 || rows[1].Distro!="Debian" ||
           rows[2].Container!="app" || rows[3].Container!="web" || rows[3].Distro!="Ubuntu") throw new Exception("Wrong selection");
        if(ClaudeDiscovery.Scan((f,a)=>null,false,notes).Count!=0) throw new Exception("False positive");
        if(ClaudeDiscovery.ValidName("app\n") || ClaudeDiscovery.ValidName("-x")) throw new Exception("Invalid name");
        Console.WriteLine("DISCOVERY-OK");
    }
}
''',encoding="utf-8")
            result = subprocess.run(["dotnet","run","--project","test.csproj"], cwd=folder,
                                    text=True,capture_output=True,timeout=90)
            self.assertIn("DISCOVERY-OK",result.stdout,result.stdout+result.stderr)
