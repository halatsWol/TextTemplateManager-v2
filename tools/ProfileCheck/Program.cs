using TextTemplateManager.Engine.Profiles;

// Checks a folder of official profiles (one folder per id) before they are signed: each must load and pass its own
// tests. Run by the signing workflow on the profiles branch; exit code 1 when anything fails.
//
// Usage: dotnet run --project tools/ProfileCheck -- <folder>
if (args.Length != 1 || !Directory.Exists(args[0]))
{
    Console.Error.WriteLine("Usage: ProfileCheck <folder with one folder per profile>");
    return 2;
}

var folders = Directory.GetDirectories(args[0]).Order(StringComparer.Ordinal).ToList();
int failed = 0;
foreach (string folder in folders)
{
    string id = Path.GetFileName(folder);
    var problems = ProfilePackage.Read(folder).CheckContent(id);
    Console.WriteLine($"{(problems.Count == 0 ? "ok    " : "FAILED")} {id}");
    foreach (string problem in problems) Console.WriteLine("       " + problem.ReplaceLineEndings("\n       "));
    if (problems.Count > 0) failed++;
}

if (folders.Count == 0) Console.Error.WriteLine("No profiles found.");
return failed > 0 || folders.Count == 0 ? 1 : 0;
