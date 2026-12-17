using System.Reflection;
var asm = Assembly.LoadFrom(Path.Combine(AppContext.BaseDirectory, "Elsa.Workflows.Management.dll"));
foreach (var t in asm.GetExportedTypes().Where(x => x.Name.Contains("Serializer")))
    Console.WriteLine($"{t.FullName}");
