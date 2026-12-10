using System;
using System.IO;
using System.IO.Compression;

namespace TerrariaVoxel_Dev.Engine.Rendering
{
    internal sealed class LocalCreaturePack : IDisposable
    {
        private readonly string _folder;
        private readonly ZipArchive _archive;

        internal LocalCreaturePack(string root)
        {
            _folder=Path.Combine(root,"java");
            string archive=Path.Combine(root,"creatures.zip");
            if (!File.Exists(archive)) return;
            try { _archive=ZipFile.OpenRead(archive); }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                ArchiveError=e.Message;
            }
        }

        internal string ArchiveError { get; }

        internal Stream Open(string name,int maximumSize)
        {
            string file=Path.Combine(_folder,name);
            if (File.Exists(file))
            {
                var stream=File.OpenRead(file);
                if (stream.Length<=maximumSize) return stream;
                stream.Dispose();
                throw new InvalidDataException($"{name} exceeds {maximumSize} bytes.");
            }
            var entry=_archive?.GetEntry(name);
            if (entry==null) return null;
            if (entry.Length>maximumSize) throw new InvalidDataException($"{name} exceeds {maximumSize} bytes.");
            return entry.Open();
        }

        public void Dispose() => _archive?.Dispose();
    }
}
