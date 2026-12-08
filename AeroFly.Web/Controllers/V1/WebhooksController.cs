using System.Text;
using AeroFly.Web.Application.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AeroFly.Web.Controllers.V1;

[ApiController]
[Route("api/v1/webhooks")]
[Produces("application/json")]
public sealed class WebhooksController : ControllerBase
{
    private readonly IStripePaymentService _stripePaymentService;
    private readonly ILogger<WebhooksController> _logger;

    public WebhooksController(
        IStripePaymentService stripePaymentService,
        ILogger<WebhooksController> logger)
    {
        _stripePaymentService = stripePaymentService;
        _logger = logger;
    }

    [HttpPost("stripe")]
    [AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [RequestSizeLimit(262_144)] // 256 KB max webhook payload
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> HandleStripeWebhook(CancellationToken ct)
    {
        var stripeSignature = Request.Headers["Stripe-Signature"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(stripeSignature))
        {
            _logger.LogWarning("Stripe webhook rejected: missing Stripe-Signature header.");
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid Webhook Request",
                Detail = "Missing webhook signature."
            });
        }

        if (Request.Body.CanSeek)
            Request.Body.Position = 0;

        using var reader = new StreamReader(Request.Body, Encoding.UTF8, leaveOpen: true);
        var rawJson = await reader.ReadToEndAsync(ct);

        if (string.IsNullOrWhiteSpace(rawJson))
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Invalid Webhook Request",
                Detail = "Webhook payload is empty."
            });
        }

        var accepted = await _stripePaymentService.HandleWebhookAsync(rawJson, stripeSignature, ct);
        if (!accepted)
        {
            return BadRequest(new ProblemDetails
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "Signature Verification Failed",
                Detail = "Unable to verify Stripe webhook signature."
            });
        }

        return Ok(new { received = true });
    }
}
