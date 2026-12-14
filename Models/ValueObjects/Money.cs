namespace Wigo.Models.ValueObjects;

public class Money
{
    public decimal Amount { get; set; }
    public string Currency { get; set; } = "VND";

    public Money() { }

    public Money(decimal amount, string currency = "VND")
    {
        Amount = amount;
        Currency = currency;
    }

    public Money Add(Money other)
    {
        return new Money(Amount + other.Amount, other.Currency);
    }

    public Money Subtract(Money other)
    {
        return new Money(Amount - other.Amount, other.Currency);
    }

    public string FormatVND()
    {
        return Amount.ToString("N0") + " ₫";
    }

    public bool IsZero()
    {
        return Amount == 0;
    }

    public int Compare(Money other)
    {
        return Amount.CompareTo(other.Amount);
    }
}