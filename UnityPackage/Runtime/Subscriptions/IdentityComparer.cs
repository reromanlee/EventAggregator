using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace reromanlee.EventAggregator
{
    /// <summary>
    /// Compares reference-type listeners strictly by object identity, bypassing <see cref="object.Equals(object)"/>
    /// overrides and Unity's destroyed-object equality operator.
    /// </summary>
    /// <typeparam name="T">Reference type to compare.</typeparam>
    internal sealed class IdentityComparer<T> : IEqualityComparer<T> where T : class
    {
        public static readonly IdentityComparer<T> Instance = new();

        private IdentityComparer()
        {
        }

        public bool Equals(T left, T right)
        {
            return ReferenceEquals(left, right);
        }

        public int GetHashCode(T instance)
        {
            return RuntimeHelpers.GetHashCode(instance);
        }
    }
}
