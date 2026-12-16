using Sage.Api;

internal sealed class MemoryJournal(TemporaryConversations memory) : IStreamJournal
{
    private readonly Dictionary<Guid,(string Session,string Prompt,Guid Revision)> open=new();
    public Task<Admission> Admit(string owner,string sid,StreamInput input,AiSettings settings)
    {
        var snapshot=memory.Snapshot(sid,input.Mode,input.Scope);
        var turn=new Admission(Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid(),snapshot.Messages);
        lock(open)open[turn.Attempt]=(sid,input.Prompt,snapshot.Revision);
        return Task.FromResult(turn);
    }
    public Task Write(Admission turn,string state,string text,EvidenceChunk[] evidence,string origin)
    {
        lock(open)
        {
            var item=open[turn.Attempt];
            if(state=="completed")memory.Complete(item.Session,item.Prompt,text,item.Revision);
        }
        return Task.CompletedTask;
    }
    public Task<bool> Cancel(string owner,string sid,Guid request)=>Task.FromResult(true);
}
