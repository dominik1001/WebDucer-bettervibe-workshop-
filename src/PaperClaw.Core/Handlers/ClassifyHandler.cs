namespace PaperClaw.Core.Handlers;

public sealed record ClassifyRequest(string RootPath);

public sealed record ClassifyResult(int Processed);

public interface IClassifyHandler
{
    Task<ClassifyResult> HandleAsync(ClassifyRequest request, CancellationToken cancellationToken);
}

public sealed class ClassifyHandler : IClassifyHandler
{
    public Task<ClassifyResult> HandleAsync(ClassifyRequest request, CancellationToken cancellationToken)
        => throw new NotImplementedException("Classify pipeline not implemented yet.");
}
