using System.Reflection;
using System.Reflection.Emit;

namespace OniNextgen.Formats.Tests.Saves.State;

/// <summary>Which fields a method and the helpers and lambdas it calls read and write: the field guard's eyes (no source files are read).</summary>
internal static class IlScan
{
    private static readonly Dictionary<short, OpCode> Codes = typeof(OpCodes)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(f => (OpCode)f.GetValue(null)!)
        .ToDictionary(o => o.Value);

    /// <summary>What <paramref name="entries"/> touch, following calls for which <paramref name="follow"/> says yes.</summary>
    public static (HashSet<FieldInfo> Reads, HashSet<FieldInfo> Writes) Touched(IEnumerable<MethodBase> entries, Func<MethodBase, bool> follow)
    {
        var reads = new HashSet<FieldInfo>();
        var writes = new HashSet<FieldInfo>();
        var seen = new HashSet<MethodBase>();
        var todo = new Stack<MethodBase>(entries);
        while (todo.TryPop(out var method))
        {
            if (!seen.Add(method) || method.GetMethodBody() is not { } body) continue;
            byte[] il = body.GetILAsByteArray()!;
            var type = method.DeclaringType;
            var typeArgs = type is { IsGenericType: true } ? type.GetGenericArguments() : null;
            var methodArgs = method is MethodInfo { IsGenericMethod: true } ? method.GetGenericArguments() : null;
            for (int at = 0; at < il.Length;)
            {
                short code = il[at++];
                if (code == 0xFE) code = (short)(0xFE00 | il[at++]);
                var op = Codes[code];
                int operand = OperandSize(op, il, at);
                if (op.OperandType is OperandType.InlineField or OperandType.InlineMethod or OperandType.InlineTok)
                {
                    var member = method.Module.ResolveMember(BitConverter.ToInt32(il, at), typeArgs, methodArgs);
                    if (member is FieldInfo field)
                    {
                        if (op == OpCodes.Ldfld || op == OpCodes.Ldflda) reads.Add(field);
                        if (op == OpCodes.Stfld || op == OpCodes.Ldflda) writes.Add(field);
                    }
                    else if (member is MethodBase callee && (op == OpCodes.Call || op == OpCodes.Callvirt || op == OpCodes.Ldftn || op == OpCodes.Newobj) && follow(callee))
                    {
                        todo.Push(callee);
                    }
                }
                at += operand;
            }
        }
        return (reads, writes);
    }

    private static int OperandSize(OpCode op, byte[] il, int at) => op.OperandType switch
    {
        OperandType.InlineNone => 0,
        OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
        OperandType.InlineVar => 2,
        OperandType.InlineI8 or OperandType.InlineR => 8,
        OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, at),
        _ => 4,
    };
}
