"""Validate the bilingual docs and locally packed Flux packages."""
import argparse
import os
from pathlib import Path
import re
import shutil
import subprocess
import tempfile
import xml.etree.ElementTree as xml
from zipfile import ZipFile

ROOT = Path(__file__).resolve().parents[1]
VERSION = "1.0.0"
NAMESPACE = "https://github.com/sunmeat/flux/"
PACKAGES = {
    "Sunmeat.Flux": set(),
    "Sunmeat.Flux.DependencyInjection": {"Sunmeat.Flux", "Microsoft.Extensions.DependencyInjection.Abstractions"},
    "Sunmeat.Flux.Diagnostics": {"Sunmeat.Flux"},
    "Sunmeat.Flux.Testing": {"Sunmeat.Flux"},
    "Sunmeat.Flux.Generators": set(),
    "Sunmeat.Flux.Analyzers": set(),
}
FRAMEWORKS = ("net8.0", "net9.0", "net10.0", "net11.0")


def require(condition, detail):
    if not condition:
        raise SystemExit(detail)


def check_readmes():
    require((ROOT / ".github/FUNDING.yml").read_text(encoding="utf-8").splitlines() == [
        "patreon: sunmeat", "custom: https://send.monobank.ua/2YRyvEGWAn"
    ], "Funding links differ from the required configuration.")
    example = (ROOT / "examples/QuickStart/Program.cs").read_text(encoding="utf-8").strip()
    for filename, translation, headings in (
        ("README.md", "README.uk.md", ("Install", "Quick start", "Sunmeat ecosystem", "❤️ Support the project")),
        ("README.uk.md", "README.md", ("Встановлення", "Швидкий старт", "Екосистема Sunmeat", "❤️ Підтримайте проєкт")),
    ):
        text = (ROOT / filename).read_text(encoding="utf-8")
        for heading in headings:
            require(f"\n## {heading}\n" in text, f"{filename}: missing {heading}.")
        for url in (
            NAMESPACE + "blob/main/" + translation, "https://sunmeat.dev/support",
            "https://www.patreon.com/sunmeat", "https://send.monobank.ua/2YRyvEGWAn",
            "https://raw.githubusercontent.com/sunmeat/flux/main/docs/flux.png",
        ):
            require(url in text, f"{filename}: missing {url}.")
        require(f"dotnet add package Sunmeat.Flux --version {VERSION}" in text, f"{filename}: invalid install command.")
        for package in PACKAGES:
            require(f"`{package}`" in text, f"{filename}: missing {package}.")
        require(re.findall(r"```csharp\n(.*?)\n```", text, re.S) == [example],
                f"{filename}: C# example differs from QuickStart.")
        prose = re.sub(r"```.*?```", "", text, flags=re.S)
        require(not re.search(r"</?[a-z][^>]*>", prose, re.I), f"{filename}: raw HTML outside code blocks.")
        for url in re.findall(r"\]\(([^)]+)\)", prose):
            require(url.startswith("https://"), f"{filename}: use an absolute HTTPS link: {url}.")
            for prefix in ("blob/main/", "tree/main/"):
                if url.startswith(NAMESPACE + prefix):
                    path = url.removeprefix(NAMESPACE + prefix).split("#", 1)[0]
                    require((ROOT / path).exists(), f"{filename}: missing {path}.")
    print("Bilingual README, examples, links and funding verified.", flush=True)


def check_archives(feed):
    for name, dependencies in PACKAGES.items():
        filename = feed / f"{name}.{VERSION}.nupkg"
        require(filename.is_file(), f"Package not found: {filename}")
        with ZipFile(filename) as archive:
            contents = set(archive.namelist())
            package = xml.fromstring(archive.read(f"{name}.nuspec"))
            package = package.find("{*}metadata")
            for field, value in (
                ("id", name), ("version", VERSION), ("authors", "Oleksandr Zahoruiko"),
                ("license", "MIT"), ("icon", "flux.png"), ("readme", "README.md"),
                ("projectUrl", "https://sunmeat.dev/"),
            ):
                require(package.findtext(f"{{*}}{field}") == value, f"{name}: wrong {field}.")
            repository = package.find("{*}repository")
            require(repository.attrib.get("url") == NAMESPACE.rstrip("/") and repository.attrib.get("commit"),
                    f"{name}: missing repository version.")
            require({"README.md", "README.uk.md", "flux.png", "LICENSE"}.issubset(contents),
                    f"{name}: missing documentation or icon.")
            png = archive.read("flux.png")
            require(png[:8] == b"\x89PNG\r\n\x1a\n" and png[16:24] == b"\0\0\0\x80" * 2 and len(png) <= 1_000_000,
                    f"{name}: invalid package icon.")
            actual_dependencies = {item.attrib["id"] for item in package.findall(".//{*}dependency")}
            require(actual_dependencies == dependencies, f"{name}: unexpected dependencies: {actual_dependencies}.")
            libraries = {path for path in contents if path.startswith("lib/") and path.endswith(".dll")}
            if name.endswith(("Generators", "Analyzers")):
                analyzers = {f"analyzers/dotnet/cs/{name}.dll"}
                if name.endswith("Analyzers"):
                    analyzers.add(f"analyzers/dotnet/cs/{name}.CodeFixes.dll")
                require(not libraries and analyzers == {p for p in contents if p.endswith(".dll")},
                        f"{name}: invalid analyzer layout.")
            else:
                expected = {f"lib/{tfm}/{name}.dll" for tfm in FRAMEWORKS}
                require(libraries == expected and {p.replace(".dll", ".xml") for p in expected} <= contents,
                        f"{name}: wrong runtime or XML documentation assets.")
                with ZipFile(feed / f"{name}.{VERSION}.snupkg") as symbols:
                    for tfm in FRAMEWORKS:
                        pdb = symbols.read(f"lib/{tfm}/{name}.pdb")
                        require(pdb.startswith(b"BSJB") and b"raw.githubusercontent.com/sunmeat/flux" in pdb,
                                f"{name}/{tfm}: invalid portable PDB or missing Source Link.")
        print(f"Verified {filename.name} ({filename.stat().st_size:,} bytes).", flush=True)


CONSUMER = """
using Microsoft.Extensions.DependencyInjection;
using Sunmeat.Flux;
using Sunmeat.Flux.DependencyInjection;
using Sunmeat.Flux.Diagnostics;
using Sunmeat.Flux.Testing;

var services = new ServiceCollection();
services.AddFlux(options => options.RegisterHandler<InstalledQuery, int, InstalledHandler>(ServiceLifetime.Scoped));
await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
var dispatcher = provider.GetRequiredService<IFlux>();
var recorder = FluxRecorder.Wrap(dispatcher);
if (await recorder.QueryAsync(new InstalledQuery(9)) != 10 || !dispatcher.Describe().ToMermaid().Contains(nameof(InstalledHandler), StringComparison.Ordinal))
{
    throw new InvalidOperationException("Installed DI or diagnostics package failed.");
}
recorder.AssertSequence(typeof(InstalledQuery));

public sealed record InstalledQuery(int Value) : IQuery<int>;

public sealed class InstalledHandler : IQueryHandler<InstalledQuery, int>
{
    public ValueTask<int> Handle(InstalledQuery request, CancellationToken cancellationToken) => new(request.Value + 1);
}
"""


def check_consumers(feed, framework):
    with tempfile.TemporaryDirectory(prefix="flux-package-check-") as temporary:
        root = Path(temporary)
        shutil.copy(ROOT / "global.json", root)
        config = root / "NuGet.config"
        configuration = xml.Element("configuration")
        sources = xml.SubElement(configuration, "packageSources")
        xml.SubElement(sources, "clear")
        xml.SubElement(sources, "add", key="local", value=str(feed))
        xml.SubElement(sources, "add", key="public", value="https://api.nuget.org/v3/index.json")
        mapping = xml.SubElement(configuration, "packageSourceMapping")
        xml.SubElement(xml.SubElement(mapping, "packageSource", key="local"), "package", pattern="Sunmeat.Flux*")
        xml.SubElement(xml.SubElement(mapping, "packageSource", key="public"), "package", pattern="*")
        xml.ElementTree(configuration).write(config, encoding="utf-8", xml_declaration=True)
        env = {**os.environ, "NUGET_PACKAGES": str(root / "cache")}

        for name, references, source in (
            ("QuickStart", {"Sunmeat.Flux": VERSION}, (ROOT / "examples/QuickStart/Program.cs").read_text(encoding="utf-8")),
            ("GeneratedDispatch", {p: VERSION for p in PACKAGES if p.endswith(("Generators", "Analyzers")) or p == "Sunmeat.Flux"},
             (ROOT / "examples/GeneratedDispatch/Program.cs").read_text(encoding="utf-8")),
            ("Extensions", {p: VERSION for p in PACKAGES if p.endswith(("DependencyInjection", "Diagnostics", "Testing"))} |
             {"Microsoft.Extensions.DependencyInjection": "10.0.0"}, CONSUMER),
        ):
            folder = root / name
            folder.mkdir()
            project = xml.Element("Project", Sdk="Microsoft.NET.Sdk")
            properties = xml.SubElement(project, "PropertyGroup")
            for key, value in {"OutputType": "Exe", "TargetFramework": framework, "Nullable": "enable",
                               "ImplicitUsings": "enable", "TreatWarningsAsErrors": "true"}.items():
                xml.SubElement(properties, key).text = value
            items = xml.SubElement(project, "ItemGroup")
            for package, version in references.items():
                xml.SubElement(items, "PackageReference", Include=package, Version=version)
            xml.ElementTree(project).write(folder / f"{name}.csproj", encoding="utf-8")
            (folder / "Program.cs").write_text(source, encoding="utf-8")
            subprocess.run(["dotnet", "restore", "--configfile", str(config)], cwd=folder, env=env, check=True)
            subprocess.run(["dotnet", "run", "-c", "Release", "--no-restore"], cwd=folder, env=env, check=True)

        generated = root / "GeneratedDispatch"
        (generated / "Invalid.cs").write_text("""
using Sunmeat.Flux;
internal static class InvalidRegistration
{
    internal static IFlux Build() => Flux.Create()
        .HandleSync<GetGreeting, string>(query => query.Name)
        .HandleSync<GetGreeting, string>(query => query.Name)
        .Build();
}
""", encoding="utf-8")
        result = subprocess.run(["dotnet", "build", "-c", "Release", "--no-restore"], cwd=generated, env=env,
                                check=False, capture_output=True, text=True)
        require(result.returncode != 0 and "error FLUX001:" in result.stdout + result.stderr,
                "The installed analyzer did not report a duplicate registration.\n" + result.stdout + result.stderr)
        print(f"Three clean {framework} consumers and packaged FLUX001 verified.", flush=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("check", choices=("readme", "package"))
    parser.add_argument("feed", type=Path, nargs="?", default=ROOT / "artifacts")
    parser.add_argument("--framework", choices=FRAMEWORKS, default="net10.0")
    args = parser.parse_args()
    if args.check == "readme":
        check_readmes()
    else:
        check_archives(args.feed.resolve())
        check_consumers(args.feed.resolve(), args.framework)
