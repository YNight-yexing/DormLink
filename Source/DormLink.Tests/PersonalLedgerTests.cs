using DormLink.Contracts;
using Xunit;

namespace DormLink.Tests;

public sealed class PersonalLedgerTests
{
    [Fact]
    public void SeparatesWhatIHaveToRepayFromWhatOthersOweMe()
    {
        var me = Guid.NewGuid();
        var other = Guid.NewGuid();
        var participants = new[] { me, other };
        var expenses = new[]
        {
            NewExpense(10.01m, me, participants),
            NewExpense(8m, other, participants)
        };

        Assert.Equal(10.01m, expenses[0].Shares.Sum(x => x.Amount));
        var first = PersonalLedgerCalculator.ForExpense(expenses[0], me);
        Assert.Equal(new PersonalExpenseAmounts(5.01m, 10.01m, 0m, 5m), first);
        var second = PersonalLedgerCalculator.ForExpense(expenses[1], me);
        Assert.Equal(new PersonalExpenseAmounts(4m, 0m, 4m, 0m), second);
        Assert.Equal(new PersonalExpenseAmounts(9.01m, 10.01m, 4m, 5m),
            PersonalLedgerCalculator.Total(expenses, me));
    }

    [Fact]
    public void PayingWithoutParticipatingDoesNotCreateSelfDebt()
    {
        var me = Guid.NewGuid();
        var other = Guid.NewGuid();
        var expense = NewExpense(6m, me, [other]);

        Assert.Equal(new PersonalExpenseAmounts(0m, 6m, 0m, 6m),
            PersonalLedgerCalculator.ForExpense(expense, me));
    }

    private static ExpenseDto NewExpense(decimal amount, Guid payer, IReadOnlyList<Guid> participants) =>
        new(Guid.NewGuid(), "公共支出", amount, payer, participants, ExpenseSplitter.Split(amount, participants),
            DateTimeOffset.Now, null, payer, true);
}
