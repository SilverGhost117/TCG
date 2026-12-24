using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Aethercrown.Core.Import
{
    /// <summary>
    /// Single parsed CSV record with its starting 1-based line number and unescaped field values.
    /// </summary>
    public sealed class CsvRecord
    {
        private readonly string[] _fields;

        /// <summary>Gets the 1-based line number where this record began.</summary>
        public int LineNumber { get; }

        /// <summary>Gets the immutable list of unescaped field values in column order.</summary>
        public IReadOnlyList<string> Fields { get; }

        /// <summary>
        /// Initializes a new <see cref="CsvRecord"/>.
        /// </summary>
        public CsvRecord(int lineNumber, IReadOnlyList<string> fields)
        {
            if (lineNumber < 1)
            {
                throw new ArgumentOutOfRangeException(nameof(lineNumber), lineNumber, "LineNumber must be >= 1.");
            }

            if (fields == null)
            {
                throw new ArgumentNullException(nameof(fields));
            }

            LineNumber = lineNumber;
            _fields = new string[fields.Count];
            for (int i = 0; i < fields.Count; i++)
            {
                _fields[i] = fields[i] ?? string.Empty;
            }

            Fields = Array.AsReadOnly(_fields);
        }
    }

    /// <summary>
    /// Immutable syntax error emitted by <see cref="Rfc4180CsvParser"/>.
    /// </summary>
    public sealed class CsvSyntaxError
    {
        /// <summary>Gets the 1-based line number of the syntax error.</summary>
        public int LineNumber { get; }

        /// <summary>Gets the diagnostic message.</summary>
        public string Message { get; }

        /// <summary>
        /// Initializes a new <see cref="CsvSyntaxError"/>.
        /// </summary>
        public CsvSyntaxError(int lineNumber, string message)
        {
            LineNumber = lineNumber;
            Message = message ?? string.Empty;
        }
    }

    /// <summary>
    /// Result of parsing raw CSV text with <see cref="Rfc4180CsvParser"/>.
    /// </summary>
    public sealed class CsvParseResult
    {
        private readonly CsvRecord[] _records;
        private readonly CsvSyntaxError[] _errors;

        /// <summary>Gets all syntactically valid records parsed from the input.</summary>
        public IReadOnlyList<CsvRecord> Records { get; }

        /// <summary>Gets all RFC 4180 syntax errors encountered.</summary>
        public IReadOnlyList<CsvSyntaxError> Errors { get; }

        /// <summary>Gets whether parsing completed with zero syntax errors.</summary>
        public bool IsSuccess => _errors.Length == 0;

        /// <summary>
        /// Initializes a new <see cref="CsvParseResult"/>.
        /// </summary>
        public CsvParseResult(IReadOnlyList<CsvRecord> records, IReadOnlyList<CsvSyntaxError> errors)
        {
            _records = CopyArray(records);
            _errors = CopyArray(errors);
            Records = Array.AsReadOnly(_records);
            Errors = Array.AsReadOnly(_errors);
        }

        private static T[] CopyArray<T>(IReadOnlyList<T> source)
        {
            if (source == null || source.Count == 0)
            {
                return Array.Empty<T>();
            }

            var copy = new T[source.Count];
            for (int i = 0; i < source.Count; i++)
            {
                copy[i] = source[i];
            }

            return copy;
        }
    }

    /// <summary>
    /// Strict RFC 4180 CSV parser supporting quoted fields containing commas, embedded newlines,
    /// and escaped double quotes ("" -&gt; "). Pure C# with zero external dependencies.
    /// </summary>
    public static class Rfc4180CsvParser
    {
        /// <summary>
        /// Parses CSV text into records and syntax errors according to RFC 4180.
        /// </summary>
        public static CsvParseResult Parse(string csvText)
        {
            if (csvText == null)
            {
                throw new ArgumentNullException(nameof(csvText));
            }

            var records = new List<CsvRecord>();
            var errors = new List<CsvSyntaxError>();

            int length = csvText.Length;
            int index = 0;

            // Strip optional UTF-8 BOM if present at byte 0.
            if (length > 0 && csvText[0] == '\uFEFF')
            {
                index = 1;
            }

            int lineNumber = 1;

            while (index < length)
            {
                int recordStartLine = lineNumber;
                var fields = new List<string>(CardCsvSchema.ExpectedColumnCount);
                bool recordFailed = false;

                while (true)
                {
                    if (index < length && csvText[index] == '"')
                    {
                        int quoteStartLine = lineNumber;
                        index++; // Consume opening quote.
                        var fieldBuilder = new StringBuilder();
                        bool closed = false;

                        while (index < length)
                        {
                            char c = csvText[index];
                            if (c == '"')
                            {
                                if (index + 1 < length && csvText[index + 1] == '"')
                                {
                                    fieldBuilder.Append('"');
                                    index += 2;
                                }
                                else
                                {
                                    closed = true;
                                    index++;
                                    break;
                                }
                            }
                            else if (c == '\r')
                            {
                                if (index + 1 < length && csvText[index + 1] == '\n')
                                {
                                    fieldBuilder.Append("\r\n");
                                    index += 2;
                                }
                                else
                                {
                                    fieldBuilder.Append('\r');
                                    index++;
                                }

                                lineNumber++;
                            }
                            else if (c == '\n')
                            {
                                fieldBuilder.Append('\n');
                                index++;
                                lineNumber++;
                            }
                            else
                            {
                                fieldBuilder.Append(c);
                                index++;
                            }
                        }

                        if (!closed)
                        {
                            errors.Add(new CsvSyntaxError(
                                quoteStartLine,
                                "Unclosed quoted field reached end of file."));
                            recordFailed = true;
                            break;
                        }

                        fields.Add(fieldBuilder.ToString());

                        if (index == length)
                        {
                            break;
                        }

                        char next = csvText[index];
                        if (next == ',')
                        {
                            index++;
                            continue;
                        }

                        if (next == '\r' || next == '\n')
                        {
                            ConsumeNewLine(csvText, ref index, ref lineNumber);
                            break;
                        }

                        errors.Add(new CsvSyntaxError(
                            lineNumber,
                            string.Format(
                                CultureInfo.InvariantCulture,
                                "Unexpected character '{0}' immediately after closing quote.",
                                next)));
                        SkipToNextLine(csvText, ref index, ref lineNumber);
                        recordFailed = true;
                        break;
                    }
                    else
                    {
                        var fieldBuilder = new StringBuilder();
                        bool endedByComma = false;

                        while (index < length)
                        {
                            char c = csvText[index];
                            if (c == ',')
                            {
                                endedByComma = true;
                                index++;
                                break;
                            }

                            if (c == '\r' || c == '\n')
                            {
                                break;
                            }

                            if (c == '"')
                            {
                                errors.Add(new CsvSyntaxError(
                                    lineNumber,
                                    "Unexpected double quote inside an unquoted field."));
                                SkipToNextLine(csvText, ref index, ref lineNumber);
                                recordFailed = true;
                                break;
                            }

                            fieldBuilder.Append(c);
                            index++;
                        }

                        if (recordFailed)
                        {
                            break;
                        }

                        fields.Add(fieldBuilder.ToString());

                        if (endedByComma)
                        {
                            continue;
                        }

                        if (index < length && (csvText[index] == '\r' || csvText[index] == '\n'))
                        {
                            ConsumeNewLine(csvText, ref index, ref lineNumber);
                        }

                        break;
                    }
                }

                if (!recordFailed)
                {
                    records.Add(new CsvRecord(recordStartLine, fields));
                }
            }

            return new CsvParseResult(records, errors);
        }

        private static void ConsumeNewLine(string text, ref int index, ref int lineNumber)
        {
            if (index >= text.Length)
            {
                return;
            }

            if (text[index] == '\r')
            {
                index++;
                if (index < text.Length && text[index] == '\n')
                {
                    index++;
                }

                lineNumber++;
            }
            else if (text[index] == '\n')
            {
                index++;
                lineNumber++;
            }
        }

        private static void SkipToNextLine(string text, ref int index, ref int lineNumber)
        {
            while (index < text.Length && text[index] != '\r' && text[index] != '\n')
            {
                index++;
            }

            ConsumeNewLine(text, ref index, ref lineNumber);
        }
    }
}
