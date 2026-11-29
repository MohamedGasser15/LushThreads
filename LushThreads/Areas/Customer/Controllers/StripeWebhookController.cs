using LushThreads.Application.ServiceInterfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Text;

namespace LushThreads.Web.Areas.Customer.Controllers
{
    /// <summary>
    /// Minimal Stripe webhook receiver that verifies Stripe-Signature and delegates to shared order confirmation.
    /// </summary>
    [ApiController]
    [Route("api/webhooks/stripe")]
    public class StripeWebhookController : ControllerBase
    {
        private readonly IStripeWebhookVerifier _webhookVerifier;
        private readonly ICartService _cartService;
        private readonly ILogger<StripeWebhookController> _logger;

        public StripeWebhookController(
            IStripeWebhookVerifier webhookVerifier,
            ICartService cartService,
            ILogger<StripeWebhookController> logger)
        {
            _webhookVerifier = webhookVerifier;
            _cartService = cartService;
            _logger = logger;
        }

        [HttpPost]
        [AllowAnonymous]
        [IgnoreAntiforgeryToken]
        public async Task<IActionResult> HandleAsync(CancellationToken cancellationToken)
        {
            string payload;
            using (var reader = new StreamReader(Request.Body, Encoding.UTF8))
            {
                payload = await reader.ReadToEndAsync(cancellationToken);
            }

            var signatureHeader = Request.Headers["Stripe-Signature"].FirstOrDefault();

            StripeWebhookEventResult verifiedEvent;
            try
            {
                verifiedEvent = _webhookVerifier.ConstructAndVerifyEvent(payload, signatureHeader);
            }
            catch (WebhookSignatureException ex)
            {
                _logger.LogWarning(ex, "Rejected Stripe webhook due to missing or invalid signature.");
                return BadRequest(new { error = "Invalid webhook signature." });
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogError(ex, "Stripe webhook configuration error.");
                return StatusCode(StatusCodes.Status500InternalServerError, new { error = "Webhook configuration error." });
            }

            var result = await _cartService.ConfirmOrderFromWebhookAsync(verifiedEvent, cancellationToken);

            return result.Outcome switch
            {
                WebhookConfirmationOutcome.Handled => Ok(new { received = true, orderId = result.OrderId }),
                WebhookConfirmationOutcome.Ignored => Ok(new { received = true, ignored = true }),
                WebhookConfirmationOutcome.ValidationRejected => BadRequest(new { error = result.Message }),
                WebhookConfirmationOutcome.TransientFailure => StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "Transient error, retry later." }),
                _ => StatusCode(StatusCodes.Status500InternalServerError)
            };
        }
    }
}
