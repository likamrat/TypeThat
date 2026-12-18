// Copyright (c) Microsoft Corporation
// The Microsoft Corporation licenses this file to you under the MIT license.
// See the LICENSE file in the project root for more information.

using System.ComponentModel;
using System.Globalization;
using System.Text;

namespace TypeThat.Core
{
    // Builds TypeThat log lines. A line never carries saved text, titles, file names or exception messages,
    // because those can hold user data; it carries event names, IDs, counts, lengths and reason codes.
    public static class TypeThatLog
    {
        private const int MaxValueLength = 64;

        public static string Event(string name, params (string Key, object? Value)[] fields)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            ArgumentNullException.ThrowIfNull(fields);
            var line = new StringBuilder("TypeThat ").Append(Code(name));
            foreach (var (key, value) in fields)
            {
                line.Append(' ').Append(Code(key)).Append('=').Append(Value(value));
            }

            return line.ToString();
        }

        public static string Failure(string name, Exception exception, params (string Key, object? Value)[] fields)
        {
            ArgumentNullException.ThrowIfNull(exception);
            var line = new StringBuilder(Event(name, fields));
            AppendException(line, exception, 0);
            return line.ToString();
        }

        private static void AppendException(StringBuilder line, Exception exception, int depth)
        {
            var indent = new string(' ', depth * 2);
            line.AppendLine().Append(indent).Append("exception=").Append(exception.GetType().FullName)
                .Append(" hresult=0x").Append(exception.HResult.ToString("X8", CultureInfo.InvariantCulture));
            switch (exception)
            {
                case TypeThatProblemException problem:
                    line.Append(" reason=").Append(problem.Problem);
                    break;
                case TextFileImport.FileReadException file:
                    line.Append(" reason=").Append(file.Reason);
                    break;
                case Win32Exception native:
                    line.Append(" native=").Append(native.NativeErrorCode.ToString(CultureInfo.InvariantCulture));
                    break;
            }

            if (exception.StackTrace is string stack)
            {
                foreach (var frame in stack.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries))
                {
                    line.AppendLine().Append(indent).Append("  ").Append(frame.Trim());
                }
            }

            Exception[] inner = exception is AggregateException aggregate ? [.. aggregate.InnerExceptions] : exception.InnerException is { } cause ? [cause] : [];
            foreach (var next in inner)
            {
                if (depth < 8)
                {
                    AppendException(line, next, depth + 1);
                }
            }
        }

        private static string Value(object? value) => value switch
        {
            null => "none",
            bool flag => flag ? "true" : "false",
            Guid id => id.ToString("D"),
            Enum code => Code(code.ToString()),
            TimeSpan span => ((long)span.TotalMilliseconds).ToString(CultureInfo.InvariantCulture) + "ms",
            IFormattable number => Code(number.ToString(null, CultureInfo.InvariantCulture)),
            _ => Code(value.ToString() ?? string.Empty),
        };

        // Keeps every value a single token, so a line stays parseable and free text can't slip in whole.
        private static string Code(string value)
        {
            var code = new StringBuilder(Math.Min(value.Length, MaxValueLength));
            foreach (var character in value.AsSpan(0, Math.Min(value.Length, MaxValueLength)))
            {
                code.Append(char.IsAsciiLetterOrDigit(character) || character is '.' or '-' or '_' or ':' or '+' ? character : '_');
            }

            return code.Length == 0 ? "none" : code.ToString();
        }
    }
}
