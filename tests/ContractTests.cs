using System;
using System.IO;
using System.Reflection;

// Verifies the built runtime DLL against the reflection contract in src/Host/KeeperLoader.cs.
// The runner passes the path of a compiled KeeperRuntime_*.dll as the only argument.
public static class ContractTests
{
    static int tests;
    static void Assert(bool condition, string name)
    {
        if (!condition)
            throw new Exception(name);
        tests++;
        Console.WriteLine("PASS " + name);
    }
    static void Require(Type type, string name, Type result, params Type[] args)
    {
        var method = type.GetMethod(name, args);
        Assert(method != null, "method exists " + name);
        Assert(method.ReturnType == result, "signature matches " + name);
        Assert(method.IsPublic && !method.IsStatic, "public instance " + name);
    }
    static void Reject(Action action, string name)
    {
        try { action(); }
        catch (InvalidDataException) { Assert(true, name); return; }
        throw new Exception("Expected rejection: " + name);
    }
    public static int Main(string[] args)
    {
        Assert(args.Length == 1 && File.Exists(args[0]),
            "runtime DLL path required; run a check build first (Build.ps1 -CheckOnly / Build-macos.py --check-only)");
        var bytes = File.ReadAllBytes(args[0]);
        string hash = RuntimeArtifact.Sha256(bytes);
        Assert(RuntimeArtifact.Sha256(new byte[0]) == "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", "known SHA-256 vector");
        var artifact = new RuntimeArtifact("runtime.dll " + hash.ToUpperInvariant() + "\n");
        Assert(artifact.Filename == "runtime.dll" && artifact.Verify(bytes) == hash, "hashed marker verifies exact DLL bytes");
        Assert(new RuntimeArtifact("legacy.dll").ExpectedSha256 == null, "legacy marker remains readable");
        var changed = (byte[])bytes.Clone();
        changed[changed.Length / 2] ^= 1;
        Reject(() => artifact.Verify(changed), "changed DLL byte rejected");
        Reject(() => artifact.Verify(new byte[0]), "truncated DLL rejected");
        foreach (string invalid in new[] { "", "../runtime.dll", "..\\runtime.dll", "C:runtime.dll", "runtime.exe", "runtime.dll bad", "runtime.dll " + new string('g', 64), "runtime.dll " + hash + " extra" })
        {
            string marker = invalid;
            Reject(() => new RuntimeArtifact(marker), "invalid runtime marker rejected: " + marker);
        }
        // Same loading path as the loader: bytes, never LoadFrom on the published file.
        var assembly = Assembly.Load(bytes);
        var type = assembly.GetType("KeeperAssistant", true);
        Assert(type.FullName == "KeeperAssistant", "global name without namespace");
        Assert(type.IsPublic && type.IsClass && type.IsSealed && !type.IsAbstract, "public sealed class");
        Assert(typeof(IDisposable).IsAssignableFrom(type), "built runtime exposes terminal host cleanup");
        var ctor = type.GetConstructor(Type.EmptyTypes);
        Assert(ctor != null && ctor.IsPublic, "public parameterless constructor");
        Require(type, "Initialize", typeof(void), typeof(string), typeof(Action<string>), typeof(string));
        Require(type, "ConfigureDiagnostics", typeof(void), typeof(Func<string, int[], Exception, string>), typeof(Func<int[][], string>));
        Require(type, "ConfigureSnapshotExport", typeof(void), typeof(bool));
        Require(type, "ConfigureHotkeys", typeof(void), typeof(int), typeof(int));
        Require(type, "Dispose", typeof(void));
        Require(type, "Tick", typeof(void));
        Require(type, "Render", typeof(void));
        Require(type, "CaptureState", typeof(string));
        Require(type, "TryStop", typeof(bool));
        Require(type, "Resume", typeof(void));
        Console.WriteLine(tests + " contract assertions passed; runtime: " + Path.GetFileName(args[0]));
        return 0;
    }
}
