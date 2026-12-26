"""Linux Build Verification for the published Worker using the pinned ASP.NET runtime."""
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "deploy"))
from pack import RUNTIME_INDEX, publish_project

PROBE = """
using Microsoft.Extensions.DependencyInjection;
using Nexus.File.Files;
using Nexus.File.Worker;
using SkiaSharp;

using var host = await FileWorker.CreateAsync(
    ["--environment=Testing", "--ConnectionStrings:File=Host=127.0.0.1;Database=fixture"]);
using var scope = host.Services.CreateScope();
var encoder = scope.ServiceProvider.GetRequiredService<IThumbnailEncoder>();
using var source = new SKBitmap(384, 192);
source.Erase(SKColors.Blue);
using var image = source.Encode(SKEncodedImageFormat.Png, 100);
var result = encoder.Encode(image.ToArray());
using var small = SKBitmap.Decode(result.Small);
using var medium = SKBitmap.Decode(result.Medium);
if (small.Width != 48 || small.Height != 24 || medium.Width != 192 || medium.Height != 96)
    throw new System.InvalidOperationException("Invalid thumbnail dimensions");
System.Console.WriteLine("Worker thumbnails OK 48x24 192x96");
"""


def verify(publish: Path) -> None:
    with tempfile.TemporaryDirectory() as temp:
        work = Path(temp)
        app = work / "app"
        if any(path.is_symlink() for path in publish.rglob("*")):
            raise ValueError("Expected an isolated Worker publish directory")
        shutil.copytree(publish, app)
        refs = "".join(f'<Reference Include="{name}"><HintPath>app/{name}.dll</HintPath></Reference>'
                       for name in ("Nexus.File.Worker", "Nexus.File.Application", "SkiaSharp",
                                    "System.Diagnostics.DiagnosticSource"))
        project = work / "Probe.csproj"
        project.write_text('<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><OutputType>Exe</OutputType>'
                           '<TargetFramework>net10.0</TargetFramework></PropertyGroup><ItemGroup>'
                           '<FrameworkReference Include="Microsoft.AspNetCore.App"/>' + refs + '</ItemGroup></Project>')
        (work / "Program.cs").write_text(PROBE)
        subprocess.run(["dotnet", "build", str(project), "-c", "Release", "-m:1", "-p:NuGetAudit=false"],
                       cwd=ROOT / "aspnet-core", check=True)
        shutil.copyfile(work / "bin/Release/net10.0/Probe.dll", app / "Probe.dll")
        subprocess.run(["docker", "run", "--rm", "--network=none", "--read-only", "--cap-drop=ALL",
                        "--user=1654", "--platform=linux/amd64", "--tmpfs", "/tmp:rw,size=16m",
                        "-v", f"{app}:/app:ro", "-w", "/app",
                        "mcr.microsoft.com/dotnet/aspnet@sha256:" + RUNTIME_INDEX, "dotnet", "exec",
                        "--depsfile", "Nexus.File.Worker.deps.json", "--runtimeconfig",
                        "Nexus.File.Worker.runtimeconfig.json", "Probe.dll"], check=True)


if __name__ == "__main__":
    with tempfile.TemporaryDirectory() as temp:
        output = Path(temp) / "worker"
        project_path = Path("aspnet-core/services/src/Nexus.File.Worker/Nexus.File.Worker.csproj")
        publish_project(ROOT, project_path, "Nexus.File.Worker", output)
        verify(output)
