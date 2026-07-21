using Microsoft.Agents.AI;

namespace HatakAlert_API.Agents.SubAgents;

public interface IHatAlertSubAgent
{
    ChatClientAgent Agent { get; }
}
