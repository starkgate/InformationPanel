using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;

namespace MusicBeePlugin
{
    // Minimal IL decoder: lists a method's instructions, with field/method operands
    // resolved. Used to recognise MusicBee's internals by what they do.
    internal static class ILReader
    {
        internal struct Instruction
        {
            public OpCode Op;
            public MemberInfo Member; // field/method operand, or null

            public FieldInfo Field => Member as FieldInfo;
            public MethodInfo Method => Member as MethodInfo;
            public bool IsCall => Op == OpCodes.Call || Op == OpCodes.Callvirt;
        }

        private static readonly Dictionary<short, OpCode> OpCodesByValue = LoadOpCodes();

        private static Dictionary<short, OpCode> LoadOpCodes()
        {
            var map = new Dictionary<short, OpCode>();
            foreach (var field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
            {
                if (field.GetValue(null) is OpCode op)
                    map[op.Value] = op;
            }
            return map;
        }

        public static List<Instruction> Read(MethodBase method)
        {
            var result = new List<Instruction>();
            byte[] il = method.GetMethodBody()?.GetILAsByteArray();
            if (il == null) return result;

            int pos = 0;
            while (pos < il.Length)
            {
                short value = il[pos++];
                if (value == 0xFE && pos < il.Length)
                    value = unchecked((short)(0xFE00 | il[pos++]));

                // not valid IL: stop rather than misread the rest
                if (!OpCodesByValue.TryGetValue(value, out OpCode op)) break;

                var instruction = new Instruction { Op = op };
                switch (op.OperandType)
                {
                    case OperandType.InlineNone:
                        break;
                    case OperandType.ShortInlineBrTarget:
                    case OperandType.ShortInlineI:
                    case OperandType.ShortInlineVar:
                        pos += 1;
                        break;
                    case OperandType.InlineVar:
                        pos += 2;
                        break;
                    case OperandType.InlineI8:
                    case OperandType.InlineR:
                        pos += 8;
                        break;
                    case OperandType.InlineSwitch:
                        pos += 4 + 4 * BitConverter.ToInt32(il, pos);
                        break;
                    case OperandType.InlineField:
                    case OperandType.InlineMethod:
                        instruction.Member = Resolve(method, BitConverter.ToInt32(il, pos));
                        pos += 4;
                        break;
                    default:
                        pos += 4;
                        break;
                }
                result.Add(instruction);
            }
            return result;
        }

        private static MemberInfo Resolve(MethodBase method, int token)
        {
            try
            {
                Type[] typeArgs = method.DeclaringType?.IsGenericType == true ? method.DeclaringType.GetGenericArguments() : null;
                Type[] methodArgs = method.IsGenericMethod ? method.GetGenericArguments() : null;
                return method.Module.ResolveMember(token, typeArgs, methodArgs);
            }
            catch
            {
                return null;
            }
        }
    }
}
