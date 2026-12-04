// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;

namespace TypeThat.Core
{
    // Appends log entries to <directory>\<prefix>_<yyyy-MM-dd>.log in the same format as the PowerToys ManagedCommon logger.
    // It lets code that runs in another module's process, such as the TypeThat page in Settings, keep its log with TypeThat's.
    public sealed class TypeThatLogFile
    {
        private static readonly Encoding Utf8 = new UTF8Encoding(false);
        private readonly object _gate = new();
        private readonly Func<DateTime> _clock;

        public TypeThatLogFile(string directory, string prefix, Func<DateTime>? clock = null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(directory);
            ArgumentException.ThrowIfNullOrWhiteSpace(prefix);
            Directory = directory;
            Prefix = prefix;
            _clock = clock ?? (() => DateTime.Now);
        }

        public string Directory { get; }

        public string Prefix { get; }

        public string CurrentPath => PathFor(_clock());

        public void Info(string message, [CallerMemberName] string memberName = "", [CallerFilePath] string sourceFilePath = "", [CallerLineNumber] int sourceLineNumber = 0) =>
            Write("Info", message, memberName, sourceFilePath, sourceLineNumber);

        public void Warning(string message, [CallerMemberName] string memberName = "", [CallerFilePath] string sourceFilePath = "", [CallerLineNumber] int sourceLineNumber = 0) =>
            Write("Warning", message, memberName, sourceFilePath, sourceLineNumber);

        public void Error(string message, [CallerMemberName] string memberName = "", [CallerFilePath] string sourceFilePath = "", [CallerLineNumber] int sourceLineNumber = 0) =>
            Write("Error", message, memberName, sourceFilePath, sourceLineNumber);

        private void Write(string level, string message, string memberName, string sourceFilePath, int sourceLineNumber)
        {
            var now = _clock();
            var fileName = Path.GetFileName(sourceFilePath);
            var entry = new StringBuilder()
                .Append('[').Append(now.TimeOfDay.ToString(null, CultureInfo.InvariantCulture)).Append("] [").Append(level).Append("] ")
                .Append(string.IsNullOrEmpty(fileName) ? "Unknown" : fileName).Append("::").Append(memberName).Append("::")
                .Append(sourceLineNumber.ToString(CultureInfo.InvariantCulture)).AppendLine();
            if (!string.IsNullOrEmpty(message))
            {
                entry.Append("    ").AppendLine(message);
            }

            var bytes = Utf8.GetBytes(entry.ToString());
            lock (_gate)
            {
                try
                {
                    System.IO.Directory.CreateDirectory(Directory);
                    using var stream = new FileStream(PathFor(now), FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                    stream.Write(bytes);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // A log entry that can't be written must never break the feature that wrote it.
                }
            }
        }

        private string PathFor(DateTime time) =>
            Path.Combine(Directory, Prefix + "_" + time.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".log");
    }
}
