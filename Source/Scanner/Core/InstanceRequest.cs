namespace Scanner.Core;

public static class InstanceRequest
{
    // Bound local IPC input; a client must not retain the only listener indefinitely.
    public static async Task<string?> ReadAsync(TextReader reader, CancellationToken cancellation)
    {
        var result = new System.Text.StringBuilder();
        var character = new char[1];
        while (await reader.ReadAsync(character.AsMemory(), cancellation) != 0)
        {
            if (character[0] == '\n') return result.ToString().TrimEnd('\r');
            if (result.Length >= 32768) throw new IOException("Instance request exceeds the maximum path length.");
            result.Append(character[0]);
        }
        return result.Length == 0 ? null : result.ToString();
    }
}
