using IFY.Shimr.Extensions;
using System;

namespace IFY.Shimr.Tests;

[TestClass]
public class EventShimTests
{
    public interface IEventTest
    {
        event EventHandler ConsoleCancelEvent;
    }

    public class EventTest
    {
        public event EventHandler ConsoleCancelEvent;

        public int _EventCount = 0;

        public EventTest()
        {
            ConsoleCancelEvent += (s, a) =>
            {
                ++_EventCount;
            };
        }

        public void FireEvent()
        {
            ConsoleCancelEvent(this, new EventArgs());
        }
    }

    [TestMethod]
    public void Can_subscribe_to_event()
    {
        var obj = new EventTest();
        Assert.AreEqual(0, obj._EventCount);

        obj.FireEvent();
        Assert.AreEqual(1, obj._EventCount);

        var shim = obj.Shim<IEventTest>()!;

        var eventFired = false;
        shim.ConsoleCancelEvent += (s, a) =>
        {
            eventFired = true;
        };

        obj.FireEvent();
        Assert.AreEqual(2, obj._EventCount);
        Assert.IsTrue(eventFired);
    }

    public static class StaticEventTarget
    {
        public static event EventHandler? Raised;
        public static void Raise() => Raised?.Invoke(null, EventArgs.Empty);
    }

    [StaticShim(typeof(StaticEventTarget))]
    public interface IStaticEventShim
    {
        event EventHandler? Raised;
        void Raise();
    }

    [TestMethod]
    public void Static_event_can_be_subscribed_via_factory_shim()
    {
        var factory = ShimBuilder.Create<IStaticEventShim>();
        var fired = false;
        EventHandler handler = (_, _) => fired = true;

        factory.Raised += handler;
        try
        {
            factory.Raise();
        }
        finally
        {
            factory.Raised -= handler;
        }

        Assert.IsTrue(fired);
    }
}
