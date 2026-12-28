using System;
using System.IO;
using System.Linq;
using Mono.Cecil;
class Metadata {
    static int Main(string[] a) {
        string[] dirs={a[1],a[2]}; int bad=0;
        using(var m=ModuleDefinition.ReadModule(a[0])) {
            var types=m.GetTypeReferences().Where(t=>t.Scope is AssemblyNameReference).ToArray();
            foreach(var group in types.GroupBy(t=>t.Scope.Name)) {
                string name=group.Key; var path=dirs.Select(d=>Path.Combine(d,name+(name=="KeePass"?".exe":".dll"))).FirstOrDefault(File.Exists);
                if(path==null){Console.WriteLine("MISSING "+name);bad++;continue;}
                using(var target=ModuleDefinition.ReadModule(path)) {
                    var asm=target.Assembly.Name;
                    if(asm.FullName!=group.First().Scope.ToString()){Console.WriteLine("IDENTITY "+asm+" != "+group.First().Scope);bad++;}
                    foreach(var t in group){
                        if(t.Name=="Stack`1")Console.WriteLine("Stack<T> => "+name);
                        if(target.GetType(t.FullName)==null){bad++;Console.WriteLine("FAIL "+name+" / "+t.FullName);}
                    }
                    Console.WriteLine(name+": "+group.Count());
                }
            }
            Console.WriteLine("Types "+types.Length+" / errors "+bad); return bad==0?0:1;
        }
    }
}
