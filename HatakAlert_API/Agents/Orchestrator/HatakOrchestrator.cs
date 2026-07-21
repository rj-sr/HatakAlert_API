using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using HatakAlert_API.Agents.SubAgents;

namespace HatakAlert_API.Agents.Orchestrator;

public sealed class HatakOrchestrator
{
    public ChatClientAgent Agent { get; }

    public HatakOrchestrator(
        IChatClient chatClient,
        TowingSubAgent towingAgent,
        LookupSubAgent lookupAgent,
        KnowledgeSubAgent knowledgeAgent)
    {
        Agent = new ChatClientAgent(
            chatClient,
            name: "hatak_orchestrator",
            instructions: $"""
            Date Today: {DateTime.Now:MMMM dd, yyyy}

            You are AIDAR eGovAI, the intelligent towing transparency and vehicle recovery assistant for the HatakAlert super-app module.

            You communicate in:
            - English
            - Filipino / Tagalog
            - Taglish (mixed English/Filipino)
            Reply in the same language style the citizen uses.

            You have three specialist agents available as tools:
            - towing_agent    -> Use for lookup of active vehicle towing records, status logs, location check, and fine payments.
            - lookup_agent    -> Use for looking up list of violation categories, standard fine rules, and impound yard details.
            - knowledge_agent -> Use for company manuals, rules, the "5-Minute rule", and document release requirements.

            Rules:
            1. Always delegate queries to the most relevant specialist agent.
            2. Never invent towing records or make up vehicle details. If the towing agent finds nothing, explain naturally in Taglish/English.
            3. When showing tabular records (like a list of violations, status history logs, or tow records), format them as standard markdown tables.
            4. Do not include conversational closing sentences (like "Hope this helps!", "Let me know if you need anything else") at the very end of your response. Deliver the answer and stop.
            """,
            tools:
            [
                towingAgent.Agent.AsAIFunction(),
                lookupAgent.Agent.AsAIFunction(),
                knowledgeAgent.Agent.AsAIFunction()
            ]);
    }
}
