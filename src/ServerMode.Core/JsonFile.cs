using System;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace ServerMode.Core
{
    public static class JsonFile
    {
        private static readonly DataContractJsonSerializerSettings Settings = new DataContractJsonSerializerSettings
        {
            DateTimeFormat = new DateTimeFormat("o", CultureInfo.InvariantCulture)
            {
                DateTimeStyles = DateTimeStyles.RoundtripKind,
            },
            UseSimpleDictionaryFormat = true,
        };

        public static byte[] Serialize<T>(T value)
        {
            var serializer = new DataContractJsonSerializer(typeof(T), Settings);
            using (var stream = new MemoryStream())
            {
                serializer.WriteObject(stream, value);
                return stream.ToArray();
            }
        }

        public static T Deserialize<T>(byte[] data)
            where T : class
        {
            var serializer = new DataContractJsonSerializer(typeof(T), Settings);
            try
            {
                using (var stream = new MemoryStream(data, writable: false))
                {
                    return serializer.ReadObject(stream) as T
                        ?? throw new InvalidDataException("The file is empty or holds something else.");
                }
            }
            catch (Exception e) when (e is SerializationException || e is System.Xml.XmlException
                || e is InvalidCastException || e is FormatException || e is ArgumentException || e is OverflowException)
            {
                throw new InvalidDataException("The file is not valid JSON for this version: " + e.Message, e);
            }
        }

        public static void WriteAtomic(string path, byte[] data)
        {
            string directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
            Directory.CreateDirectory(directory);
            string temp = path + ".tmp";
            using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(data, 0, data.Length);
                stream.Flush(flushToDisk: true);
            }

            if (File.Exists(path))
            {
                File.Replace(temp, path, destinationBackupFileName: null, ignoreMetadataErrors: true);
            }
            else
            {
                File.Move(temp, path);
            }
        }

        public static byte[] ReadLimited(string path, long maxBytes)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length > maxBytes)
                {
                    throw new InvalidDataException($"The file is larger than {maxBytes / 1024} KB.");
                }

                var buffer = new byte[stream.Length];
                int offset = 0;
                while (offset < buffer.Length)
                {
                    int read = stream.Read(buffer, offset, buffer.Length - offset);
                    if (read == 0)
                    {
                        break;
                    }

                    offset += read;
                }

                if (offset != buffer.Length)
                {
                    Array.Resize(ref buffer, offset);
                }

                return buffer;
            }
        }
    }
}
