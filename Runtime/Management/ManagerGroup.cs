using System;
using System.Collections.Generic;

namespace PschLib.Management
{
    /// <summary>
    /// Starts managers in dependency order and stops them in reverse order.
    /// A group may be started again after shutdown or a failed initialization.
    /// </summary>
    public sealed class ManagerGroup : IManager
    {
        private readonly IManager[] managers;
        private bool transitioning;

        public bool IsInitialized { get; private set; }

        public ManagerGroup(params IManager[] managers)
        {
            if (managers == null)
                throw new ArgumentNullException(nameof(managers));

            this.managers = (IManager[])managers.Clone();
            for (int i = 0; i < managers.Length; i++)
            {
                if (managers[i] == null)
                    throw new ArgumentException($"Manager at index {i} is null.", nameof(managers));

                for (int j = 0; j < i; j++)
                    if (ReferenceEquals(managers[i], managers[j]))
                        throw new ArgumentException($"Duplicate manager at index {i}.", nameof(managers));
            }
        }

        public void Initialize()
        {
            if (transitioning || IsInitialized)
                throw new InvalidOperationException("The manager group is already active or changing state.");

            transitioning = true;
            int started = 0;
            try
            {
                // Count the current manager before calling it so it can release partial work.
                while (started < managers.Length)
                    managers[started++].Initialize();

                IsInitialized = true;
            }
            catch (Exception initializationError)
            {
                var errors = StopManagers(started);
                if (errors == null)
                    throw;

                errors.Insert(0, initializationError);
                throw new AggregateException("Manager initialization and rollback failed.", errors);
            }
            finally
            {
                transitioning = false;
            }
        }

        public void Shutdown()
        {
            if (transitioning)
                throw new InvalidOperationException("The manager group is changing state.");
            if (!IsInitialized)
                return;

            transitioning = true;
            IsInitialized = false;
            try
            {
                var errors = StopManagers(managers.Length);
                if (errors != null)
                    throw new AggregateException("Manager shutdown failed.", errors);
            }
            finally
            {
                transitioning = false;
            }
        }

        private List<Exception> StopManagers(int count)
        {
            List<Exception> errors = null;
            for (int i = count - 1; i >= 0; i--)
            {
                try
                {
                    managers[i].Shutdown();
                }
                catch (Exception error)
                {
                    (errors ??= new List<Exception>()).Add(error);
                }
            }
            return errors;
        }
    }
}
