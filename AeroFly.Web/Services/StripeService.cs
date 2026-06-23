using Stripe;
using Microsoft.Extensions.Configuration;
using AeroFly.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace AeroFly.Web.Services;

public interface IStripeService
{
    Task<PaymentIntent> CreatePaymentIntentAsync(decimal amount, string currency = "usd");
    Task<PaymentIntent> GetPaymentIntentAsync(string paymentIntentId);
    Task<PaymentIntent> ConfirmPaymentIntentAsync(string paymentIntentId);
    Task<bool> HandleWebhookAsync(string json, string signature);
}

public class StripeService : IStripeService
{
    private readonly IConfiguration _config;
    private readonly ApplicationDbContext _context;

    public StripeService(IConfiguration config, ApplicationDbContext context)
    {
        _config = config;
        _context = context;
        StripeConfiguration.ApiKey = _config["Stripe:SecretKey"];
    }

    public async Task<PaymentIntent> CreatePaymentIntentAsync(decimal amount, string currency = "usd")
    {
        var options = new PaymentIntentCreateOptions
        {
            Amount = (long)(amount * 100),
            Currency = currency,
            PaymentMethodTypes = new List<string> { "card" },
            Metadata = new Dictionary<string, string>
            {
                { "booking_id", "" },
                { "user_email", "" }
            }
        };

        var service = new PaymentIntentService();
        return await service.CreateAsync(options);
    }

    public async Task<PaymentIntent> GetPaymentIntentAsync(string paymentIntentId)
    {
        var service = new PaymentIntentService();
        return await service.GetAsync(paymentIntentId);
    }

    public async Task<PaymentIntent> ConfirmPaymentIntentAsync(string paymentIntentId)
    {
        var service = new PaymentIntentService();
        return await service.ConfirmAsync(paymentIntentId);
    }

    public async Task<bool> HandleWebhookAsync(string json, string signature)
    {
        try
        {
            var stripeEvent = EventUtility.ConstructEvent(
                json,
                signature,
                _config["Stripe:WebhookSecret"]
            );

            // ✅ استخدمي الـ Type كـ string
            switch (stripeEvent.Type)
            {
                case "payment_intent.succeeded":
                    var paymentIntent = stripeEvent.Data.Object as PaymentIntent;
                    if (paymentIntent != null)
                    {
                        await HandleSuccessfulPayment(paymentIntent);
                    }
                    break;

                case "payment_intent.payment_failed":
                    var failedPaymentIntent = stripeEvent.Data.Object as PaymentIntent;
                    if (failedPaymentIntent != null)
                    {
                        await HandleFailedPayment(failedPaymentIntent);
                    }
                    break;
            }

            return true;
        }
        catch
        {
            return false;
        }
    }

    private async Task HandleSuccessfulPayment(PaymentIntent paymentIntent)
    {
        // TODO: Update booking status to confirmed
        await Task.CompletedTask;
    }

    private async Task HandleFailedPayment(PaymentIntent paymentIntent)
    {
        // TODO: Update booking status to payment failed
        await Task.CompletedTask;
    }
}