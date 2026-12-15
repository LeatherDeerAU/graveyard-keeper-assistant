using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text.Json;

internal static class SetupResources
{
    internal static Dictionary<string, string> Hashes(string file)
    {
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        using (var stream = File.OpenRead(file))
        using (var pe = new PEReader(stream))
        {
            var metadata = pe.GetMetadataReader();
            var directory = pe.PEHeaders.CorHeader.ResourcesDirectory;
            var resources = pe.GetSectionData(directory.RelativeVirtualAddress);
            foreach (var handle in metadata.ManifestResources)
            {
                var entry = metadata.GetManifestResource(handle);
                string name = metadata.GetString(entry.Name);
                if (!entry.Implementation.IsNil)
                    throw new InvalidDataException("External Setup resource: " + name);
                int offset = checked((int)entry.Offset);
                var reader = resources.GetReader(offset, directory.Size - offset);
                byte[] data = reader.ReadBytes(reader.ReadInt32());
                hashes.Add(name, Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant());
            }
        }
        return hashes;
    }

#if !TEST
    static int Main(string[] args)
    {
        if (args.Length != 1)
        {
            Console.Error.WriteLine("Expected a single Setup executable");
            return 1;
        }
        Console.WriteLine(JsonSerializer.Serialize(Hashes(args[0])));
        return 0;
    }
#endif
}
