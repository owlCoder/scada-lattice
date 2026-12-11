using ScadaLattice.Application.HMI;
using ScadaLattice.Application.HMI.Commands;
using ScadaLattice.Application.HMI.Queries;

namespace ScadaLattice.HmiTests.Support;

public sealed class HmiTestContext
{
    public static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    public static readonly Guid ProjectId = Guid.NewGuid();
    public const string ActorId = "operator-1";
    public const string CorrelationId = "correlation-1";

    public HmiTestContext(Guid projectId, ProjectRole? role = null)
    {
        Repository = new InMemoryHmiRepository();
        UnitOfWork = new FakeHmiUnitOfWork(Repository);
        AccessReader = new FakeProjectAccessReader();
        if (role is not null)
        {
            AccessReader.SetRole(projectId, ActorId, role.Value);
        }

        Audit = new FakeHmiAuditPort();
        TimeProvider = new FixedTimeProvider(Now);
        var validator = new HmiScreenBindingValidator(new EmptyTagLookup());
        CreateScreen = new CreateScreenHandler(Repository, UnitOfWork, AccessReader, Audit, TimeProvider);
        SaveDraft = new SaveScreenDraftHandler(Repository, UnitOfWork, AccessReader, Audit, TimeProvider);
        GetForEdit = new GetScreenForEditHandler(Repository, AccessReader, Audit, TimeProvider);
        GetPublished = new GetPublishedScreenHandler(Repository, AccessReader, Audit, TimeProvider);
        Publish = new PublishScreenHandler(
            Repository, UnitOfWork, AccessReader, Audit, validator, TimeProvider);
        List = new ListScreensHandler(Repository, AccessReader, Audit, TimeProvider);
    }

    public InMemoryHmiRepository Repository { get; }
    public FakeHmiUnitOfWork UnitOfWork { get; }
    public FakeProjectAccessReader AccessReader { get; }
    public FakeHmiAuditPort Audit { get; }
    public FixedTimeProvider TimeProvider { get; }
    public CreateScreenHandler CreateScreen { get; }
    public SaveScreenDraftHandler SaveDraft { get; }
    public GetScreenForEditHandler GetForEdit { get; }
    public GetPublishedScreenHandler GetPublished { get; }
    public PublishScreenHandler Publish { get; }
    public ListScreensHandler List { get; }
    public Exception? AuditFailure
    {
        set => Audit.Failure = value;
    }
}
