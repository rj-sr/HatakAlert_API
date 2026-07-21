using System.Collections.Concurrent;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Agents.AI;
using HatakAlert_API.Agents.Orchestrator;

namespace HatakAlert_API.Controllers;

[ApiController]
[Route("api/[controller]")]
public sealed class ChatController : ControllerBase
{
    private readonly HatakOrchestrator _orchestrator;
    private static readonly ConcurrentDictionary<string, AgentSession> _sessions = new();

    public ChatController(HatakOrchestrator orchestrator)
    {
        _orchestrator = orchestrator;
    }

    public record ChatRequest(
        string? SessionId,
        string Message);

    public record ChatResponse(
        string SessionId,
        string Reply);

    /// <summary>
    /// Converse with the eGovAI Towing Assistant (HatakAlert Chatbot)
    /// </summary>
    [HttpPost("ask")]
    public async Task<IActionResult> Ask([FromBody] ChatRequest request, CancellationToken cancellationToken)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Message))
        {
            return BadRequest(new { message = "Message is required." });
        }

        string sessionId = request.SessionId ?? string.Empty;

        if (string.IsNullOrWhiteSpace(sessionId))
        {
            sessionId = "session-" + Guid.NewGuid().ToString("N")[..8];
        }

        // Retrieve or create the agent session state in memory
        if (!_sessions.TryGetValue(sessionId, out var session))
        {
            session = await _orchestrator.Agent.CreateSessionAsync(cancellationToken);
            _sessions[sessionId] = session;
        }

        try
        {
            // Execute Orchestrator agent pipeline
            AgentResponse response = await _orchestrator.Agent.RunAsync(
                request.Message,
                session,
                cancellationToken: cancellationToken);

            return Ok(new ChatResponse(
                SessionId: sessionId,
                Reply: response.ToString()
            ));
        }
        catch (Exception ex)
        {
            return StatusCode(500, new { message = $"AI Chatbot execution failed: {ex.Message}" });
        }
    }

    /// <summary>
    /// Clear and reset the conversation session history
    /// </summary>
    [HttpPost("reset/{sessionId}")]
    public IActionResult ResetSession(string sessionId)
    {
        if (_sessions.TryRemove(sessionId, out _))
        {
            return Ok(new { message = $"Session '{sessionId}' has been cleared successfully." });
        }

        return NotFound(new { message = $"Session '{sessionId}' not found." });
    }
}
