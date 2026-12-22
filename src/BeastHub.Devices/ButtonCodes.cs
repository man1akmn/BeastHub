using BeastHub.Core;

namespace BeastHub.Devices;

internal static class ButtonCodes
{
    // Keyboard/Keypad usage page 07. The firmware accepts one usage with left modifiers.
    private static readonly Dictionary<byte, string> Keys = CreateKeyTable();

    private static Dictionary<byte, string> CreateKeyTable()
    {
        var keys = new Dictionary<byte, string>
        {
            [39] = "0", [40] = "Enter", [41] = "Escape", [42] = "Backspace",
            [43] = "Tab", [44] = "Space"
        };
        for (byte n = 0; n < 26; n++) keys[(byte)(4 + n)] = ((char)('A' + n)).ToString();
        for (byte n = 1; n <= 9; n++) keys[(byte)(29 + n)] = n.ToString();
        for (byte n = 1; n <= 12; n++) keys[(byte)(57 + n)] = $"F{n}";
        return keys;
    }

    internal static string? Decode(ReadOnlySpan<byte> payload)
    {
        if (payload is [1, 1, >= 1 and <= 5, ..]) return MouseSettings.StandardButtons[payload[2] - 1];
        if (payload is [7, 1, 6, ..]) return "Dpi";
        if (payload is not [4, 2, <= 7, _, ..] || !Keys.TryGetValue(payload[3], out string? key))
            return null;
        var mask = payload[2];
        return "Key:" + ((mask & 1) != 0 ? "Ctrl+" : "") + ((mask & 2) != 0 ? "Shift+" : "") +
               ((mask & 4) != 0 ? "Alt+" : "") + key;
    }

    internal static byte[] Encode(string action)
    {
        int index = Array.IndexOf(MouseSettings.StandardButtons, action);
        if (index >= 0) return [1, 1, (byte)(index + 1)];
        if (action == "Dpi") return [7, 1, 6];
        if (action.StartsWith("Key:", StringComparison.Ordinal))
        {
            string[] parts = action[4..].Split('+');
            byte mask = (byte)((parts.Contains("Ctrl") ? 1 : 0) |
                               (parts.Contains("Shift") ? 2 : 0) | (parts.Contains("Alt") ? 4 : 0));
            byte key = Keys.FirstOrDefault(pair => pair.Value == parts[^1]).Key;
            byte[] data = [4, 2, mask, key];
            if (Decode(data) == action) return data;
        }
        throw new DeviceProblem(DeviceStatus.Unsupported);
    }

    // Find an order which retains BOTH primary actions even if unplugged between reports.
    internal static IEnumerable<int> Order(string[] current, string[] target)
    {
        string[] live = [.. current];
        while (!live.SequenceEqual(target))
        {
            bool progress = false;
            for (int i = 0; i < 5; i++)
            {
                if (live[i] == target[i]) continue;
                string original = live[i];
                live[i] = target[i];
                if (!live.Contains("Left") || !live.Contains("Right"))
                {
                    live[i] = original;
                    continue;
                }
                progress = true;
                yield return i + 1;
            }
            if (!progress) throw new DeviceProblem(DeviceStatus.Unsupported);
        }
    }
}
