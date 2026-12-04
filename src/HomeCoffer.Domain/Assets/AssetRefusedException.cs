namespace HomeCoffer.Domain.Assets;

/// <summary>The store refuses an asset write; <see cref="Problem"/> says why, so a dialog can show the reason.</summary>
public sealed class AssetRefusedException : InvalidOperationException
{
    public AssetRefusedException()
    {
    }

    public AssetRefusedException(string message)
        : base(message)
    {
    }

    public AssetRefusedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    public AssetRefusedException(AssetProblem problem, string message)
        : base(message) => Problem = problem;

    public AssetProblem Problem { get; }
}
