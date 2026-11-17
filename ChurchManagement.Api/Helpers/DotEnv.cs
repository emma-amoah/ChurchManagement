namespace ChurchManagement.Api.Helpers;

// Loads a local ".env" file into environment variables, so secrets can live in one git-ignored file
// instead of appsettings.json. Real environment variables always win over the file.
//
// One setting per line, KEY=VALUE. Nested settings use a double underscore, which is how .NET
// reads them from the environment:   Sms__ApiKey=abc123
// Blank lines and lines starting with # are ignored. Quotes around a value are optional.
// Do not put a trailing comment after a value: everything after the "=" is the value.
public static class DotEnv
{
    public static void Load(string path)
    {
        if (!File.Exists(path)) return;

        foreach (var raw in File.ReadAllLines(path))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            if (line.StartsWith("export ", StringComparison.Ordinal)) line = line[7..].TrimStart();

            var eq = line.IndexOf('=');
            if (eq <= 0) continue;

            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();
            if (value.Length >= 2 && ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
                value = value[1..^1];

            if (Environment.GetEnvironmentVariable(key) is null)
                Environment.SetEnvironmentVariable(key, value);
        }
    }
}
