using PaperClaw.Core.Domain;

namespace PaperClaw.Core.Tests;

public sealed class ScaffoldSmokeTests
{
    [Fact]
    public void DomainTypes_AreReachable()
    {
        var category = new Category("Bills", "/tmp/bills");
        var document = new Document(
            SourcePath: "/tmp/bills/sample.pdf",
            Timestamp: DateTimeOffset.UnixEpoch,
            Category: category,
            PlainText: "hello");

        Assert.Equal("Bills", document.Category.Name);
    }
}
