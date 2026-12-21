using IFY.Shimr.Extensions;
using System.Collections.Generic;
using System.Linq;

namespace IFY.Shimr.Tests;

[TestClass]
public class SignatureEnumerableChangeTests
{
    public class ReturnTypeTest
    {
        private IEnumerable<string> _enum = ["a", "b", "c"];
        public IEnumerable<string> GetEnum()
        {
            return _enum;
        }
        public void SetEnum(IEnumerable<string> arr)
        {
            _enum = arr;
        }
    }
    public interface IToString
    {
        string ToString();
    }
    public interface ICoveredEnumMethodTest
    {
        IEnumerable<IToString> GetEnum();
    }
    public interface ICoveredEnumSetMethodTest
    {
        void SetEnum([TypeShim(typeof(IEnumerable<string>))] IEnumerable<IToString> arr);
    }

    [TestMethod]
    public void Can_shim_method_with_covered_enum_return_type()
    {
        var obj = new ReturnTypeTest();

        var shim = (IShim)obj.Shim<ICoveredEnumMethodTest>()!;

        Assert.AreSame(obj, shim.Unshim());
    }

    [TestMethod]
    public void Can_get_enum_result_as_shims()
    {
        var obj = new ReturnTypeTest();

        var shim = obj.Shim<ICoveredEnumMethodTest>()!;
        var res = shim.GetEnum();

        Assert.AreEqual(3, res.Count());
        var arr = res.Unshim<string>().ToArray();
        CollectionAssert.AreEqual(obj.GetEnum().ToArray(), arr);
    }

    [TestMethod]
    public void Can_set_enum_parameter_as_appropriate_shims()
    {
        var obj = new ReturnTypeTest();
        var data = (IEnumerable<string>)["1", "2", "3"];

        var shim = obj.Shim<ICoveredEnumSetMethodTest>()!;
        var arr = data.Select(d => d.Shim<IToString>()!).ToArray();
        shim.SetEnum(arr);

        var res = obj.GetEnum();
        CollectionAssert.AreEqual(data.ToArray(), res.ToArray());
    }

    [TestMethod]
    public void Enumerable_shim_handles_null_input_and_null_elements()
    {
        IEnumerable<object>? nullItems = null;
        Assert.IsNull(nullItems.Shim<IToString>());

        object?[] itemsWithNull = ["first", null!, "third"];
        var shims = itemsWithNull.Shim<IToString>()!.ToArray();

        Assert.HasCount(3, shims);
        Assert.AreEqual("first", shims[0]!.ToString());
        Assert.IsNull(shims[1]);
        Assert.AreEqual("third", shims[2]!.ToString());
    }

    public class LazyEnumTarget
    {
        public int EnumeratedCount { get; private set; }

        public IEnumerable<string> GetLazy()
        {
            EnumeratedCount++;
            yield return "a";
            EnumeratedCount++;
            yield return "b";
        }
    }

    public interface ILazyEnumShim
    {
        IEnumerable<IToString> GetLazy();
    }

    [TestMethod]
    public void Lazy_enumerable_return_override_does_not_eagerly_enumerate()
    {
        var target = new LazyEnumTarget();
        var shim = target.Shim<ILazyEnumShim>()!;

        var seq = shim.GetLazy();
#if SHIMR_SG
        Assert.AreEqual(0, target.EnumeratedCount);

        var first = seq.First();
        Assert.AreEqual("a", first.ToString());
        Assert.AreEqual(1, target.EnumeratedCount);
#else
        // Dynamic ShimBuilder.Shim<T>(IEnumerable<object>) materializes an array
        Assert.AreEqual(2, target.EnumeratedCount);
        Assert.AreEqual("a", seq.First().ToString());
#endif
    }
}
