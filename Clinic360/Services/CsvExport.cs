using System.Text;

namespace Clinic360.Services
{
    public static class CsvExport
    {
        public static byte[] Build(IEnumerable<string[]> rows)
        {
            var text = new StringBuilder();
            foreach (var row in rows)
                text.Append(string.Join(",", row.Select(Escape))).Append("\r\n");

            // The byte order mark makes Excel read the file as UTF-8
            return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(text.ToString())).ToArray();
        }

        private static string Escape(string? value)
        {
            value ??= "";
            // Stops spreadsheet programs from running a value as a formula
            if (value.Length > 0 && "=+-@\t\r".IndexOf(value[0]) >= 0) value = "'" + value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }
}