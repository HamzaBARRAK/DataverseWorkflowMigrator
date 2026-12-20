using System;
using System.Activities;
using System.Globalization;
using Microsoft.Xrm.Sdk;
using Microsoft.Xrm.Sdk.Workflow;

namespace WMRef.Activities
{
    /// <summary>
    /// Synthetic custom workflow activity of the reference corpus: computes a discount rate from the revenue and the
    /// number of employees of an account. It reads nothing and writes nothing in Dataverse; its only purpose is to give
    /// the reference workflows inputs and outputs of several types (Money, int, EntityReference, decimal, string).
    /// </summary>
    public sealed class CalculateDiscount : CodeActivity
    {
        [RequiredArgument]
        [Input("Revenue")]
        public InArgument<Money> Revenue { get; set; } = null!;

        [Input("Employees")]
        [Default("0")]
        public InArgument<int> Employees { get; set; } = null!;

        [Input("Account")]
        [ReferenceTarget("account")]
        public InArgument<EntityReference> Account { get; set; } = null!;

        [Output("Discount rate")]
        public OutArgument<decimal> DiscountRate { get; set; } = null!;

        [Output("Summary")]
        public OutArgument<string> Summary { get; set; } = null!;

        protected override void Execute(CodeActivityContext context)
        {
            var revenue = Revenue.Get(context)?.Value ?? 0m;
            var employees = Employees.Get(context);
            var account = Account.Get(context);

            var rate = Rate(revenue, employees);

            DiscountRate.Set(context, rate);
            Summary.Set(context, string.Format(CultureInfo.InvariantCulture,
                "Discount {0}% (revenue {1:N0}, employees {2}{3})",
                rate, revenue, employees, account == null ? string.Empty : ", account " + account.Id));
        }

        /// <summary>10% from 1,000,000 of revenue, 5% from 100,000, plus 2 points from 500 employees.</summary>
        public static decimal Rate(decimal revenue, int employees)
        {
            var rate = revenue >= 1_000_000m ? 10m : revenue >= 100_000m ? 5m : 0m;
            return employees >= 500 ? rate + 2m : rate;
        }
    }
}
