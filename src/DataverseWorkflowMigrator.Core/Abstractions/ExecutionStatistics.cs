using System;

namespace DataverseWorkflowMigrator.Core.Abstractions
{
    /// <summary>System jobs (<c>asyncoperation</c>) of one workflow definition, all its activations included.</summary>
    public sealed class ExecutionStatistics
    {
        /// <summary>Runs started over the last 30 days.</summary>
        public int Runs30Days { get; set; }

        /// <summary>Runs over the last 30 days that ended in Failed.</summary>
        public int Failures30Days { get; set; }

        /// <summary>Runs over the last 30 days still waiting (wait steps, postponed).</summary>
        public int Waiting30Days { get; set; }

        /// <summary>Runs started over the last 90 days.</summary>
        public int Runs90Days { get; set; }

        public DateTime? LastRun { get; set; }

        /// <summary>True when a count hit the platform aggregate limit (50,000): the numbers are then a lower bound.</summary>
        public bool Truncated { get; set; }

        public double? FailureRate => Runs30Days == 0 ? (double?)null : (double)Failures30Days / Runs30Days;
    }
}
