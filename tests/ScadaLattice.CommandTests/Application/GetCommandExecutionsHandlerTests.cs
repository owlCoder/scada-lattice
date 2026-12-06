using ScadaLattice.Application.Commands;
using ScadaLattice.Application.Exceptions;
using ScadaLattice.CommandTests.Support;
using ScadaLattice.Domain.Commands;
using static ScadaLattice.CommandTests.Support.CommandHandlerFixture;

namespace ScadaLattice.CommandTests.Application;

public class GetCommandExecutionsHandlerTests
{
    private readonly CommandHandlerFixture _f = new();

    [Fact]
    public async Task Viewer_SeesSucceededAndRejectedCommands_NewestFirst()
    {
        var succeeded = await _f.Handler.HandleAsync(SetPump(_f.I1));
        _f.Time.Now = _f.Time.Now.AddSeconds(1);
        var rejected = await Assert.ThrowsAsync<CommandRejectedException>(() =>
            _f.Handler.HandleAsync(SetPump(_f.I1, key: "key-2")));
        _f.CurrentUser.UserId = Viewer;

        var page = await _f.History.ListAsync(new GetCommandExecutionsQuery(ProjectId, _f.I1));

        Assert.Equal(2, page.TotalCount);
        Assert.Equal(new[] { rejected.CommandExecutionId, succeeded.CommandExecutionId }, page.Items.Select(item => item.CommandExecutionId));
        Assert.Equal(CommandStatus.Rejected, page.Items[0].Outcome);
        Assert.Equal("STATE_VERSION_CONFLICT", page.Items[0].ReasonCode);
        Assert.Equal(CommandStatus.Succeeded, page.Items[1].Outcome);
        Assert.Equal(Operator, page.Items[1].ActorId);
        Assert.Equal("corr-1", page.Items[1].CorrelationId);
    }

    [Fact]
    public async Task HistoryOfI1_DoesNotContainI2()
    {
        await _f.Handler.HandleAsync(SetPump(_f.I2));

        var page = await _f.History.ListAsync(new GetCommandExecutionsQuery(ProjectId, _f.I1));

        Assert.Empty(page.Items);
    }

    [Fact]
    public async Task OneExecution_CanBeRead_ButNotThroughAnotherInstance()
    {
        var result = await _f.Handler.HandleAsync(SetPump(_f.I1));

        var execution = await _f.History.GetAsync(new GetCommandExecutionQuery(ProjectId, _f.I1, result.CommandExecutionId));
        Assert.Equal(InitialVersion + 1, execution.ResultingStateVersion);

        await Assert.ThrowsAsync<CommandExecutionNotFoundException>(() =>
            _f.History.GetAsync(new GetCommandExecutionQuery(ProjectId, _f.I2, result.CommandExecutionId)));
        await Assert.ThrowsAsync<CommandExecutionNotFoundException>(() =>
            _f.History.GetAsync(new GetCommandExecutionQuery(ProjectId, _f.I1, Guid.NewGuid())));
    }

    [Fact]
    public async Task NonMember_GetsNotFound_AndUnauthenticated_Is401()
    {
        _f.CurrentUser.UserId = Outsider;
        await Assert.ThrowsAsync<CommandInstanceNotFoundException>(() =>
            _f.History.ListAsync(new GetCommandExecutionsQuery(ProjectId, _f.I1)));

        _f.CurrentUser.UserId = null;
        await Assert.ThrowsAsync<UnauthenticatedException>(() =>
            _f.History.ListAsync(new GetCommandExecutionsQuery(ProjectId, _f.I1)));
    }

    [Fact]
    public async Task InstanceOfAnotherProject_IsNotFound()
    {
        await Assert.ThrowsAsync<CommandInstanceNotFoundException>(() =>
            _f.History.ListAsync(new GetCommandExecutionsQuery(ProjectId, _f.OtherProjectInstance)));
    }

    [Theory]
    [InlineData(0, 50)]
    [InlineData(1, 0)]
    [InlineData(1, 201)]
    public async Task InvalidPage_IsRejected(int page, int pageSize)
    {
        var error = await Assert.ThrowsAsync<InvalidCommandQueryException>(() =>
            _f.History.ListAsync(new GetCommandExecutionsQuery(ProjectId, _f.I1, page, pageSize)));

        Assert.Equal("COMMAND_QUERY_INVALID", error.Code);
    }
}
