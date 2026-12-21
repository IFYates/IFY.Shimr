using IFY.Shimr.Extensions;

namespace IFY.Shimr.Tests;

[TestClass]
public class StructTests
{
    public interface IToString
    {
        string ToString();
    }

    [TestMethod]
    public void Can_unshim_Int32()
    {
        var num = 12345;
        var shim = num.Shim<IToString>()!;
        var sh2 = (IShim)shim;
        var num2 = (int)sh2.Unshim();
        Assert.AreEqual(num, num2);
    }

    [TestMethod]
    public void Can_shim_Int32()
    {
        var num = 12345;
        var shim = num.Shim<IToString>()!;
        Assert.AreEqual(num.ToString(), shim.ToString());
    }

    public struct MutableCounter
    {
        public int Count;
        public void Increment() => Count++;
    }

    public interface IMutableCounterShim
    {
        int Count { get; set; }
        void Increment();
    }

    [TestMethod]
    public void Mutable_struct_shim_mutates_stored_copy()
    {
        var counter = new MutableCounter { Count = 1 };
        var shim = counter.Shim<IMutableCounterShim>()!;

        shim.Increment();
        Assert.AreEqual(2, shim.Count);

        shim.Count = 10;
        Assert.AreEqual(10, shim.Count);
        Assert.AreEqual(10, ((MutableCounter)((IShim)shim).Unshim()).Count);
    }
}
