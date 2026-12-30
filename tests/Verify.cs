using System;
using System.IO;
using Mono.Cecil;

internal static class Verify
{
    static int Main(string[] args)
    {
        using (var resolver=new DefaultAssemblyResolver())
        {
            resolver.AddSearchDirectory(Path.Combine(args[0],"MelonLoader"));
            resolver.AddSearchDirectory(Path.Combine(args[0],"MelonLoader","Managed"));
            var options=new ReaderParameters { AssemblyResolver=resolver };
            using (var module=ModuleDefinition.ReadModule(args[1],options))
            {
                int count=0;
                foreach(var member in module.GetMemberReferences())
                {
                    if(member.DeclaringType.Scope.Name=="mscorlib" || member.DeclaringType.Scope.Name=="System.Core") continue;
                    if(member.Resolve()==null)
                    {
                        Console.Error.WriteLine("Unable to resolve "+member.FullName);
                        return 1;
                    }
                    count++;
                }
                Console.WriteLine(count+" linked member references resolved");
            }
        }
        return 0;
    }
}
