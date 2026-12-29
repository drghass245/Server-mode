using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization;
using System.Text;

namespace ServerMode.Core
{
    public enum ActivityKind
    {
        Info = 0,
        Success = 1,
        Warning = 2,
        Error = 3,
    }

    [DataContract(Name = "entry", Namespace = "")]
    public sealed class ActivityEntry
    {
        public const int MaxTitle = 200;
        public const int MaxDetails = 4000;
        public const int MaxTechnical = 8000;

        public ActivityEntry(DateTime timeUtc, ActivityKind kind, string title, string? details = null, string? technical = null)
        {
            TimeUtc = timeUtc;
            Kind = kind;
            Title = title;
            Details = details;
            Technical = technical;
        }

        [DataMember(Name = "time", Order = 0)]
        public DateTime TimeUtc { get; private set; }

        [DataMember(Name = "kind", Order = 1)]
        public ActivityKind Kind { get; private set; }

        [DataMember(Name = "title", Order = 2)]
        public string Title { get; private set; }

        [DataMember(Name = "details", Order = 3, EmitDefaultValue = false)]
        public string? Details { get; private set; }

        [DataMember(Name = "technical", Order = 4, EmitDefaultValue = false)]
        public string? Technical { get; private set; }

        internal ActivityEntry? Sanitized()
        {
            string title = Clean(Title, MaxTitle, allowNewLines: false);
            if (title.Length == 0 || !Enum.IsDefined(typeof(ActivityKind), Kind))
            {
                return null;
            }

            DateTime time = TimeUtc.Kind == DateTimeKind.Local ? TimeUtc.ToUniversalTime() : DateTime.SpecifyKind(TimeUtc, DateTimeKind.Utc);
            string? details = Details == null ? null : Clean(Details, MaxDetails, allowNewLines: true);
            string? technical = Technical == null ? null : Clean(Technical, MaxTechnical, allowNewLines: true);
            return new ActivityEntry(time, Kind, title, details, technical);
        }

        private static string Clean(string? text, int maxLength, bool allowNewLines)
        {
            if (text == null)
            {
                return string.Empty;
            }

            var builder = new StringBuilder(Math.Min(text.Length, maxLength));
            foreach (char c in text)
            {
                if (builder.Length >= maxLength)
                {
                    break;
                }

                if (c == '\n' && allowNewLines)
                {
                    builder.Append(c);
                }
                else if (!char.IsControl(c))
                {
                    builder.Append(c);
                }
            }

            return builder.ToString().Trim();
        }
    }

    public sealed class ActivityLog
    {
        private const long MaxFileBytes = 8 * 1024 * 1024;
        private readonly object sync = new object();
        private readonly List<ActivityEntry> entries = new List<ActivityEntry>();
        private readonly string? path;
        private int linesInFile;

        public ActivityLog(string? path, int capacity = 500)
        {
            this.path = path;
            Capacity = capacity;
        }

        public event EventHandler? Changed;

        public int Capacity { get; }

        public string? LastFileError { get; private set; }

        public void Load()
        {
            if (path == null || !File.Exists(path))
            {
                return;
            }

            try
            {
                string[] lines = Encoding.UTF8.GetString(JsonFile.ReadLimited(path, MaxFileBytes)).Split('\n');
                lock (sync)
                {
                    entries.Clear();
                    foreach (string line in lines)
                    {
                        ActivityEntry? entry = ParseLine(line);
                        if (entry != null)
                        {
                            entries.Add(entry);
                        }
                    }

                    linesInFile = lines.Length;
                    TrimToCapacity();
                }
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidDataException)
            {
                LastFileError = e.Message;
            }
        }

        public void Add(ActivityEntry entry)
        {
            ActivityEntry? clean = entry.Sanitized();
            if (clean == null)
            {
                return;
            }

            lock (sync)
            {
                entries.Add(clean);
                TrimToCapacity();
                WriteToDisk(clean);
            }

            Changed?.Invoke(this, EventArgs.Empty);
        }

        public void Add(ActivityKind kind, string title, string? details = null, string? technical = null) =>
            Add(new ActivityEntry(DateTime.UtcNow, kind, title, details, technical));

        public IReadOnlyList<ActivityEntry> GetRecent(int max)
        {
            lock (sync)
            {
                var result = new List<ActivityEntry>(Math.Min(max, entries.Count));
                for (int i = entries.Count - 1; i >= 0 && result.Count < max; i--)
                {
                    result.Add(entries[i]);
                }

                return result;
            }
        }

        private static ActivityEntry? ParseLine(string line)
        {
            string trimmed = line.Trim();
            if (trimmed.Length == 0)
            {
                return null;
            }

            try
            {
                return JsonFile.Deserialize<ActivityEntry>(Encoding.UTF8.GetBytes(trimmed)).Sanitized();
            }
            catch (InvalidDataException)
            {
                return null;
            }
        }

        private void TrimToCapacity()
        {
            if (entries.Count > Capacity)
            {
                entries.RemoveRange(0, entries.Count - Capacity);
            }
        }

        private void WriteToDisk(ActivityEntry entry)
        {
            if (path == null)
            {
                return;
            }

            try
            {
                if (linesInFile >= Capacity + (Capacity / 5))
                {
                    var all = new StringBuilder();
                    foreach (ActivityEntry kept in entries)
                    {
                        all.Append(Encoding.UTF8.GetString(JsonFile.Serialize(kept))).Append('\n');
                    }

                    JsonFile.WriteAtomic(path, new UTF8Encoding(false).GetBytes(all.ToString()));
                    linesInFile = entries.Count;
                }
                else
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
                    File.AppendAllText(path, Encoding.UTF8.GetString(JsonFile.Serialize(entry)) + "\n", new UTF8Encoding(false));
                    linesInFile++;
                }

                LastFileError = null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                LastFileError = e.Message;
            }
        }
    }
}
