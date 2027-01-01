// Local read-only metadata preflight; not a replacement for Dungeon Helper validation.
// No plugin code is loaded or executed.
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

if (args.Length != 1)
{
    Console.Error.WriteLine("Usage: SecurityAudit <plugin.dll>");
    return 2;
}
try
{
    using var stream = File.OpenRead(args[0]);
    using var pe = new PEReader(stream);
    var md = pe.GetMetadataReader();
    var violations = new List<string>();

    string TypeName(EntityHandle handle)
    {
        if (handle.Kind == HandleKind.TypeReference)
        {
            var t = md.GetTypeReference((TypeReferenceHandle)handle);
            return md.GetString(t.Namespace) + "." + md.GetString(t.Name);
        }
        if (handle.Kind == HandleKind.TypeDefinition)
        {
            var t = md.GetTypeDefinition((TypeDefinitionHandle)handle);
            return md.GetString(t.Namespace) + "." + md.GetString(t.Name);
        }
        return "";
    }

    var forbiddenTypes = new HashSet<string>(StringComparer.Ordinal)
    {
        "System.Runtime.Loader.AssemblyLoadContext",
        "System.Runtime.InteropServices.NativeLibrary",
        "System.Reflection.Emit.DynamicMethod",
        "System.Reflection.Emit.ILGenerator",
        "System.Reflection.Emit.AssemblyBuilder",
        "System.Reflection.Emit.MethodBuilder",
        "System.Reflection.Emit.TypeBuilder"
    };
    var forbiddenMembers = new HashSet<string>(StringComparer.Ordinal)
    {
        "System.Runtime.InteropServices.Marshal.GetDelegateForFunctionPointer",
        "System.Reflection.Assembly.Load",
        "System.Reflection.Assembly.LoadFile",
        "System.Reflection.Assembly.LoadFrom",
        "System.Reflection.Assembly.UnsafeLoadFrom"
    };
    foreach (var handle in md.CustomAttributes)
    {
        var attr = md.GetCustomAttribute(handle);
        var ctor = attr.Constructor;
        var type = ctor.Kind switch
        {
            HandleKind.MemberReference => md.GetMemberReference((MemberReferenceHandle)ctor).Parent,
            HandleKind.MethodDefinition => (EntityHandle)md.GetMethodDefinition((MethodDefinitionHandle)ctor).GetDeclaringType(),
            _ => default
        };
        if (TypeName(type) == "System.Security.UnverifiableCodeAttribute")
            violations.Add("UnverifiableCodeAttribute (unsafe assembly code)");
    }
    foreach (var handle in md.MethodDefinitions)
    {
        var method = md.GetMethodDefinition(handle);
        // XP Advisor does not require any direct P/Invoke; reject all of it.
        if ((method.Attributes & MethodAttributes.PinvokeImpl) != 0)
            violations.Add("Native P/Invoke: " + md.GetString(method.Name));
    }
    foreach (var handle in md.TypeReferences)
    {
        var name = TypeName(handle);
        if (forbiddenTypes.Contains(name)) violations.Add("Type reference: " + name);
    }
    foreach (var handle in md.MemberReferences)
    {
        var member = md.GetMemberReference(handle);
        var name = TypeName(member.Parent) + "." + md.GetString(member.Name);
        if (forbiddenMembers.Contains(name)) violations.Add("Member reference: " + name);
    }
    if (violations.Count > 0)
    {
        foreach (var item in violations.Distinct()) Console.Error.WriteLine("FAIL: " + item);
        return 1;
    }
    Console.WriteLine("PASS: Security metadata preflight (no unsafe assembly marker, P/Invoke or listed restricted references).");
    Console.WriteLine("Dungeon Helper retains final authority to approve or reject this build.");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine("Security preflight could not inspect assembly: " + ex.Message);
    return 2;
}
