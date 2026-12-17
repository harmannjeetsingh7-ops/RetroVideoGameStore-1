
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RetroVideoGameStore.Data;
using RetroVideoGameStore.Models;
using Stripe.Checkout;

namespace RetroVideoGameStore.Controllers
{
    [Authorize]
    public class PaymentController : Controller
    {
        private readonly ApplicationDbContext _context;
        private readonly IConfiguration _configuration;

        public PaymentController(
            ApplicationDbContext context,
            IConfiguration configuration)
        {
            _context = context;
            _configuration = configuration;
        }

        // Convert dollars to cents
        private static long GetCents(double price)
        {
            return (long)Math.Round(
                (decimal)price * 100,
                MidpointRounding.AwayFromZero);
        }

        // Create Stripe payment session
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Start()
        {
            var secretKey = _configuration["Stripe:SecretKey"];

            if (string.IsNullOrWhiteSpace(secretKey) ||
                !secretKey.StartsWith("sk_test_"))
            {
                return BadRequest("Stripe test key is not configured.");
            }

            var draft = HttpContext.Session
                .GetObject<Order>("Order");

            if (draft == null ||
                draft.CustomerId != User.Identity?.Name ||
                draft.PaymentAttemptId == null ||
                draft.OrderDetails == null ||
                !draft.OrderDetails.Any())
            {
                return RedirectToAction("Checkout", "Shop");
            }

            // Find an existing payment attempt
            var order = await _context.Orders
                .Include(o => o.OrderDetails)
                .FirstOrDefaultAsync(o =>
                    o.PaymentAttemptId == draft.PaymentAttemptId &&
                    o.CustomerId == User.Identity!.Name);

            // Save pending order
            if (order == null)
            {
                order = draft;

                order.OrderTotal = order.OrderDetails!
                    .Sum(d => GetCents(d.Price) * d.Quantity) / 100.0;

                order.OrderDate = DateTime.Now;

                _context.Orders.Add(order);
                await _context.SaveChangesAsync();
            }

            var service = new SessionService(
                new Stripe.StripeClient(secretKey));

            // Reuse an existing Stripe session
            if (!string.IsNullOrEmpty(order.StripeSessionId))
            {
                var existing = await service.GetAsync(
                    order.StripeSessionId);

                if (existing.PaymentStatus == "paid")
                {
                    return RedirectToAction(nameof(Success),
                        new
                        {
                            id = order.OrderId,
                            session_id = existing.Id
                        });
                }

                if (existing.Status == "open" &&
                    !string.IsNullOrEmpty(existing.Url))
                {
                    return Redirect(existing.Url);
                }

                return RedirectToAction("Checkout", "Shop");
            }

            var amount = order.OrderDetails!
                .Sum(d => GetCents(d.Price) * d.Quantity);

            if (amount <= 0)
            {
                return BadRequest("Invalid order total.");
            }

            // Local development address
            var domain = "https://localhost:7008";

            var options = new SessionCreateOptions
            {
                Mode = "payment",

                ClientReferenceId = order.OrderId.ToString(),

                LineItems = new List<SessionLineItemOptions>
                {
                    new SessionLineItemOptions
                    {
                        Quantity = 1,

                        PriceData = new SessionLineItemPriceDataOptions
                        {
                            Currency = "cad",

                            UnitAmount = amount,

                            ProductData =
                                new SessionLineItemPriceDataProductDataOptions
                                {
                                    Name = "Retro Games Order #" +
                                           order.OrderId
                                }
                        }
                    }
                },

                SuccessUrl = domain +
                    "/Payment/Success/" + order.OrderId +
                    "?session_id={CHECKOUT_SESSION_ID}",

                CancelUrl = domain + "/Payment/Cancel"
            };

            var session = await service.CreateAsync(
                options,
                new Stripe.RequestOptions
                {
                    IdempotencyKey =
                        "retro-order-" + order.OrderId
                });

            order.StripeSessionId = session.Id;

            await _context.SaveChangesAsync();

            return Redirect(session.Url);
        }

        // Verify successful payment
        [HttpGet]
        public async Task<IActionResult> Success(
            int id, string session_id)
        {
            var order = await _context.Orders
                .Include(o => o.OrderDetails)
                .FirstOrDefaultAsync(o =>
                    o.OrderId == id &&
                    o.CustomerId == User.Identity!.Name);

            if (order == null ||
                string.IsNullOrEmpty(session_id) ||
                order.StripeSessionId != session_id)
            {
                return NotFound();
            }

            var secretKey = _configuration["Stripe:SecretKey"];

            if (string.IsNullOrWhiteSpace(secretKey) ||
                !secretKey.StartsWith("sk_test_"))
            {
                return BadRequest("Stripe test key is missing.");
            }

            var service = new SessionService(
                new Stripe.StripeClient(secretKey));

            var session = await service.GetAsync(session_id);

            var expectedAmount = order.OrderDetails!
                .Sum(d => GetCents(d.Price) * d.Quantity);

            // Confirm payment directly with Stripe
            if (session.PaymentStatus != "paid" ||
                session.AmountTotal != expectedAmount ||
                session.Currency != "cad" ||
                session.ClientReferenceId != order.OrderId.ToString() ||
                session.Livemode)
            {
                return BadRequest("Payment has not been verified.");
            }

            // Complete order only once
            if (!order.IsPaid)
            {
                order.IsPaid = true;

                var draft = HttpContext.Session
                    .GetObject<Order>("Order");

                var customerId = HttpContext.Session
                    .GetString("CustomerId");

                var clearCart = false;

                if (customerId != null &&
                    draft?.PaymentAttemptId == order.PaymentAttemptId)
                {
                    var cartItems = await _context.Carts
                        .Where(c => c.CustomerId == customerId)
                        .ToListAsync();

                    var currentItems = cartItems
                        .OrderBy(c => c.ProductId)
                        .Select(c =>
                            (c.ProductId, c.Quantity, GetCents(c.Price)));

                    var orderedItems = order.OrderDetails!
                        .OrderBy(d => d.ProductId)
                        .Select(d =>
                            (d.ProductId, d.Quantity, GetCents(d.Price)));

                    // Only clear the cart if it has not changed
                    if (currentItems.SequenceEqual(orderedItems))
                    {
                        _context.Carts.RemoveRange(cartItems);
                        clearCart = true;
                    }
                }

                try
                {
                    await _context.SaveChangesAsync();
                }
                catch (DbUpdateConcurrencyException)
                {
                    return RedirectToAction(nameof(Success),
                        new { id, session_id });
                }

                if (clearCart)
                {
                    HttpContext.Session.SetInt32("ItemCount", 0);
                    HttpContext.Session.Remove("Order");
                }
            }

            return View(order);
        }

        // Payment cancelled
        [HttpGet]
        public IActionResult Cancel()
        {
            return View();
        }
    }
}
