using System;
using System.Collections.Generic;
using NUnit.Framework;
using PschLib.Management;

namespace PschLib.Tests
{
    public sealed class ManagerGroupTests
    {
        private sealed class Probe : IManager
        {
            private readonly List<string> log;
            private readonly string name;
            public Action OnInitialize;
            public Action OnShutdown;

            public Probe(List<string> log, string name)
            {
                this.log = log;
                this.name = name;
            }

            public void Initialize()
            {
                log.Add("+" + name);
                OnInitialize?.Invoke();
            }

            public void Shutdown()
            {
                log.Add("-" + name);
                OnShutdown?.Invoke();
            }
        }

        private readonly List<string> log = new List<string>();

        [SetUp]
        public void SetUp() => log.Clear();

        [Test]
        public void Managers_StartInOrder_StopInReverse_CanRestart()
        {
            var input = new IManager[] { new Probe(log, "A"), new Probe(log, "B") };
            var group = new ManagerGroup(input);
            input[0] = null;
            group.Initialize();
            Assert.That(group.IsInitialized, Is.True);
            Assert.Throws<InvalidOperationException>(group.Initialize);
            group.Shutdown();
            group.Shutdown();
            Assert.That(group.IsInitialized, Is.False);
            group.Initialize();
            group.Shutdown();
            Assert.That(log, Is.EqualTo(new[] { "+A", "+B", "-B", "-A", "+A", "+B", "-B", "-A" }));
        }

        [Test]
        public void InvalidManagers_FailBeforeInitialization()
        {
            var manager = new Probe(log, "A");
            Assert.Throws<ArgumentNullException>(() => new ManagerGroup(null));
            Assert.Throws<ArgumentException>(() => new ManagerGroup(manager, null));
            Assert.Throws<ArgumentException>(() => new ManagerGroup(manager, manager));
            Assert.That(log, Is.Empty);
        }

        [Test]
        public void FailedInitialization_CleansPartialManager_SkipsLaterManagers_AndCanRetry()
        {
            var failure = new InvalidOperationException();
            var second = new Probe(log, "B") { OnInitialize = () => throw failure };
            var group = new ManagerGroup(new Probe(log, "A"), second, new Probe(log, "C"));
            Assert.That(Assert.Throws<InvalidOperationException>(group.Initialize), Is.SameAs(failure));
            Assert.That(group.IsInitialized, Is.False);
            group.Shutdown();
            Assert.That(log, Is.EqualTo(new[] { "+A", "+B", "-B", "-A" }));
            second.OnInitialize = null;
            group.Initialize();
            Assert.That(group.IsInitialized, Is.True);
            group.Shutdown();
        }

        [Test]
        public void RollbackFailure_PreservesOriginalAndAllCleanupErrors()
        {
            var start = new Exception("start");
            var first = new Exception("first");
            var second = new Exception("second");
            var group = new ManagerGroup(
                new Probe(log, "A") { OnShutdown = () => throw first },
                new Probe(log, "B") { OnInitialize = () => throw start, OnShutdown = () => throw second });
            var error = Assert.Throws<AggregateException>(group.Initialize);
            Assert.That(error.InnerExceptions, Is.EqualTo(new[] { start, second, first }));
            Assert.That(log, Is.EqualTo(new[] { "+A", "+B", "-B", "-A" }));
        }

        [Test]
        public void ShutdownFailure_DoesNotSkipEarlierManagers()
        {
            var group = new ManagerGroup(new Probe(log, "A"),
                new Probe(log, "B") { OnShutdown = () => throw new Exception() });
            group.Initialize();
            Assert.Throws<AggregateException>(group.Shutdown);
            group.Shutdown();
            Assert.That(group.IsInitialized, Is.False);
            Assert.That(log, Is.EqualTo(new[] { "+A", "+B", "-B", "-A" }));
        }

        [Test]
        public void LifecycleCallbacks_CannotReenterGroup()
        {
            var manager = new Probe(log, "A");
            var group = new ManagerGroup(manager);
            manager.OnInitialize = () => Assert.Throws<InvalidOperationException>(group.Shutdown);
            manager.OnShutdown = () => Assert.Throws<InvalidOperationException>(group.Initialize);
            group.Initialize();
            group.Shutdown();
            Assert.That(log, Is.EqualTo(new[] { "+A", "-A" }));
        }
    }
}
