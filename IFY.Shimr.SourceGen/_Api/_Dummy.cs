namespace IFY.Shimr.Extensions
{
    /// <summary>
    /// Exists only to stub the namespace prior to source generation.
    /// </summary>
    internal class Shimr
    {
        private Shimr() { }
    }
}

namespace IFY.Shimr
{
    internal static class ShimBuilder
    {
        public static object Create(Type interfaceType) => throw new NotImplementedException();
        public static T Create<T>() => throw new NotImplementedException();
        public static object Shim(Type interfaceType, object? inst) => throw new NotImplementedException();
        public static T Shim<T>(object? inst) => throw new NotImplementedException();
        public static T[] Shim<T>(IEnumerable<object>? inst) => throw new NotImplementedException();
        public static void IgnoreMissingMembers<T>() where T : class => throw new NotImplementedException();
        public static T Unshim<T>(object shim) => throw new NotImplementedException();
        public static T[] Unshim<T>(IEnumerable<object> shims) => throw new NotImplementedException();
    }
}