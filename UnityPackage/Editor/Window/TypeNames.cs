using System;
using System.Collections.Generic;
using System.Text;

namespace reromanlee.EventAggregator.Editor
{
    /// <summary>
    /// Cached readable display names for trace types formatting generics as <c>Name&lt;Argument&gt;</c>. Main thread only.
    /// </summary>
    internal static class TypeNames
    {
        private const string UnknownName = "Unknown";

        private static readonly Dictionary<Type, string> cache = new();

        public static string Get(Type type)
        {
            if (type == null)
            {
                return UnknownName;
            }

            if (!cache.TryGetValue(type, out string name))
            {
                name = Format(type);
                cache.Add(type, name);
            }
            return name;
        }

        private static string Format(Type type)
        {
            if (!type.IsGenericType)
            {
                return type.Name;
            }

            string name = type.Name;
            int aritySeparator = name.IndexOf('`');
            StringBuilder builder = new(aritySeparator >= 0 ? name.Substring(0, aritySeparator) : name);
            builder.Append('<');
            Type[] arguments = type.GetGenericArguments();
            for (int index = 0; index < arguments.Length; index++)
            {
                if (index > 0)
                {
                    builder.Append(", ");
                }
                builder.Append(Get(arguments[index]));
            }
            return builder.Append('>').ToString();
        }
    }
}
