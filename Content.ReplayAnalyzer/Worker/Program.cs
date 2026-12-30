using System.Runtime.Loader;

AssemblyLoadContext.Default.Resolving += (_, name) =>
{
    var path = Path.Combine(AppContext.BaseDirectory, $"{name.Name}.dll");
    return File.Exists(path) ? AssemblyLoadContext.Default.LoadFromAssemblyPath(path) : null;
};

if (args.Length == 0)
    return 1;

// #wrapmyshit
Importer.Run(args);
return 0;
