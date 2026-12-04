namespace HomeCoffer.Domain.Loans;

/// <summary>The store refuses a loan write; <see cref="Problem"/> says why, so a dialog can show the reason.</summary>
public sealed class LoanRefusedException : InvalidOperationException
{
    public LoanRefusedException()
    {
    }

    public LoanRefusedException(string message)
        : base(message)
    {
    }

    public LoanRefusedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public LoanRefusedException(LoanProblem problem, string message)
        : base(message) => Problem = problem;

    public LoanProblem Problem { get; }
}
