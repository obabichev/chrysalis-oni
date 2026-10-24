using System.Numerics;
using System.Text.Json;

namespace OniNextgen.Simulation;

/// <summary>
/// One continue as a JSON object (spec §7.30), shared by the 5a continue file (<see cref="JsonCheckpointStore"/>) and the
/// save slots of milestone 6: <c>{"level":1,"savePoint":5,"position":[x,y,z],"facing":f,"health":h,"maxHealth":m,
/// "pendingHypo":p,"clips":c,"cells":c,"hypos":h,"shields":s,"cloaks":c,"lsi":b,"keys":k,"weapons":[{"class":"w1_tap",
/// "magazine":7}],"ignore":b}</c>.
/// </summary>
public static class CheckpointJson
{
    public static void Write(Utf8JsonWriter w, Checkpoint c)
    {
        w.WriteStartObject();
        w.WriteNumber("level", c.Level);
        w.WriteNumber("savePoint", c.SavePoint);
        w.WriteStartArray("position");
        w.WriteNumberValue(c.Position.X);
        w.WriteNumberValue(c.Position.Y);
        w.WriteNumberValue(c.Position.Z);
        w.WriteEndArray();
        w.WriteNumber("facing", c.Facing);
        w.WriteNumber("health", c.Health);
        w.WriteNumber("maxHealth", c.MaxHealth);
        w.WriteNumber("pendingHypo", c.PendingHypo);
        w.WriteNumber("clips", c.Clips);
        w.WriteNumber("cells", c.Cells);
        w.WriteNumber("hypos", c.Hypos);
        w.WriteNumber("shields", c.Shields);
        w.WriteNumber("cloaks", c.Cloaks);
        w.WriteBoolean("lsi", c.Lsi);
        w.WriteNumber("keys", c.Keys);
        w.WriteStartArray("weapons");
        foreach (var slot in c.Weapons)
        {
            w.WriteStartObject();
            w.WriteString("class", slot.Class);
            w.WriteNumber("magazine", slot.Magazine);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteBoolean("ignore", c.Ignore);
        w.WriteEndObject();
    }

    /// <exception cref="FormatException">The element is not a continue (a field missing or of the wrong kind).</exception>
    public static Checkpoint Read(JsonElement c)
    {
        try
        {
            var p = c.GetProperty("position");
            return new Checkpoint(
                c.GetProperty("level").GetInt32(), c.GetProperty("savePoint").GetInt32(),
                new Vector3(p[0].GetSingle(), p[1].GetSingle(), p[2].GetSingle()), c.GetProperty("facing").GetSingle(),
                c.GetProperty("health").GetInt32(), c.GetProperty("maxHealth").GetInt32(), c.GetProperty("pendingHypo").GetInt32(),
                c.GetProperty("clips").GetInt32(), c.GetProperty("cells").GetInt32(), c.GetProperty("hypos").GetInt32(),
                c.GetProperty("shields").GetInt32(), c.GetProperty("cloaks").GetInt32(), c.GetProperty("lsi").GetBoolean(),
                c.GetProperty("keys").GetInt32(),
                c.GetProperty("weapons").EnumerateArray()
                    .Select(w => new WeaponSlot(w.GetProperty("class").GetString() ?? "", w.GetProperty("magazine").GetInt32())).ToList(),
                c.GetProperty("ignore").GetBoolean());
        }
        catch (Exception e) when (e is KeyNotFoundException or InvalidOperationException or IndexOutOfRangeException or FormatException
                                       or OverflowException or ArgumentException)
        {
            throw new FormatException($"not a continue: {e.Message}", e);
        }
    }
}
