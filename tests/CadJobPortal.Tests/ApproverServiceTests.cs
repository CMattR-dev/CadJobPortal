using CadJobPortal.Data;
using CadJobPortal.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CadJobPortal.Tests;

public class ApproverServiceTests : IDisposable
{
    private readonly TestServices _services = new();
    private ApproverService Approvers => _services.Get<ApproverService>();

    public void Dispose() => _services.Dispose();

    private static string TokenFrom(string link) => link[(link.IndexOf("#t=", StringComparison.Ordinal) + 3)..];

    [Fact]
    public async Task Assign_returns_a_link_that_identifies_the_approver()
    {
        var (approver, link) = await Approvers.AssignAsync("Jane Doe", "jane@example.com", isBackup: false);

        Assert.StartsWith("https://portal.test/approve.html#t=", link);
        Assert.Equal(approver.Id, Approvers.FindByToken(TokenFrom(link))!.Id);
    }

    [Fact]
    public async Task Only_a_hash_of_the_token_is_stored()
    {
        var (_, link) = await Approvers.AssignAsync("Jane Doe", "jane@example.com", isBackup: false);
        string token = TokenFrom(link);

        using var scope = _services.Get<IServiceScopeFactory>().CreateScope();
        var stored = await scope.ServiceProvider.GetRequiredService<EnterpriseDbContext>().Approvers.SingleAsync();

        Assert.NotEqual(token, stored.TokenHash);
        Assert.Equal(ApproverService.Hash(token), stored.TokenHash);
    }

    [Fact]
    public async Task Reassigning_a_slot_kills_the_old_link()
    {
        var (_, oldLink) = await Approvers.AssignAsync("Old Approver", "", isBackup: false);
        var (_, newLink) = await Approvers.AssignAsync("New Approver", "", isBackup: false);

        Assert.Null(Approvers.FindByToken(TokenFrom(oldLink)));
        Assert.Equal("New Approver", Approvers.FindByToken(TokenFrom(newLink))!.Name);
    }

    [Fact]
    public async Task Primary_and_backup_slots_are_independent()
    {
        var (_, primary) = await Approvers.AssignAsync("Primary", "", isBackup: false);
        var (_, backup) = await Approvers.AssignAsync("Backup", "", isBackup: true);

        Assert.NotNull(Approvers.FindByToken(TokenFrom(primary)));
        Assert.Equal("Backup Approver", Approvers.FindByToken(TokenFrom(backup))!.RoleLabel);
        Assert.Equal(2, Approvers.GetActive().Count);
    }

    [Fact]
    public async Task Revoked_approver_can_no_longer_sign_in()
    {
        var (approver, link) = await Approvers.AssignAsync("Jane Doe", "", isBackup: false);

        Assert.True(await Approvers.RevokeAsync(approver.Id));
        Assert.Null(Approvers.FindByToken(TokenFrom(link)));
        Assert.False(await Approvers.RevokeAsync(approver.Id)); // already revoked
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-real-token")]
    public void Bad_tokens_are_rejected(string? token)
    {
        Assert.Null(Approvers.FindByToken(token));
    }
}
