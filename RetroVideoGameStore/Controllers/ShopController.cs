
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RetroVideoGameStore.Data;
using RetroVideoGameStore.Models;

namespace RetroVideoGameStore.Controllers
{
    public class ShopController : Controller
    {
        private readonly ApplicationDbContext _context;

        public ShopController(ApplicationDbContext context)
        {
            _context = context;
        }

        // Display categories
        public IActionResult Index()
        {
            var categories = _context.Categories
                .OrderBy(c => c.Name)
                .ToList();

            return View(categories);
        }

        // Browse games
        public IActionResult Browse(int id)
        {
            var category = _context.Categories.Find(id);

            if (category == null)
            {
                return NotFound();
            }

            ViewBag.CategoryName = category.Name;

            var products = _context.Products
                .Where(p => p.CategoryId == id)
                .OrderBy(p => p.Name)
                .ToList();

            return View(products);
        }

        // Add product to cart
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult AddToCart(int ProductId, int Quantity)
        {
            var product = _context.Products.Find(ProductId);

            if (product == null || Quantity < 1 || Quantity > 99)
            {
                return BadRequest();
            }

            var customerId = GetCustomerId();

            var cartItem = _context.Carts.FirstOrDefault(
                c => c.ProductId == ProductId &&
                c.CustomerId == customerId);

            if (cartItem != null)
            {
                if (cartItem.Quantity + Quantity > 99)
                {
                    return BadRequest("Maximum quantity is 99.");
                }

                cartItem.Quantity += Quantity;
            }
            else
            {
                var cart = new Cart
                {
                    ProductId = ProductId,
                    CustomerId = customerId,
                    Quantity = Quantity,
                    Price = product.Price,
                    DateCreated = DateTime.Now
                };

                _context.Carts.Add(cart);
            }

            _context.SaveChanges();

            HttpContext.Session.Remove("Order");

            return RedirectToAction(nameof(Cart));
        }

        // Display shopping cart
        [HttpGet]
        public IActionResult Cart()
        {
            var customerId = GetCustomerId();

            var cartItems = _context.Carts
                .Include(c => c.Product)
                .Where(c => c.CustomerId == customerId)
                .ToList();

            HttpContext.Session.SetInt32(
                "ItemCount",
                cartItems.Sum(c => c.Quantity));

            return View(cartItems);
        }

        // Remove product from cart
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult RemoveFromCart(int id)
        {
            var customerId = GetCustomerId();

            var cartItem = _context.Carts.FirstOrDefault(
                c => c.Id == id &&
                c.CustomerId == customerId);

            if (cartItem != null)
            {
                _context.Carts.Remove(cartItem);
                _context.SaveChanges();

                HttpContext.Session.Remove("Order");
            }

            return RedirectToAction(nameof(Cart));
        }

        // Identify customer session
        private string GetCustomerId()
        {
            if (HttpContext.Session.GetString("CustomerId") == null)
            {
                HttpContext.Session.SetString(
                    "CustomerId",
                    Guid.NewGuid().ToString());
            }

            return HttpContext.Session.GetString("CustomerId")!;
        }

        // GET: Checkout
        [Authorize]
        [HttpGet]
        public IActionResult Checkout()
        {
            var customerId = GetCustomerId();

            if (!_context.Carts.Any(
                c => c.CustomerId == customerId))
            {
                return RedirectToAction(nameof(Cart));
            }

            var order = HttpContext.Session
                .GetObject<Order>("Order");

            if (order != null &&
                order.CustomerId == User.Identity?.Name)
            {
                return View(order);
            }

            return View();
        }

        // POST: Checkout
        [Authorize]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public IActionResult Checkout(
            [Bind("FirstName,LastName,Address,City,Province,PostalCode,Phone")]
            Order order)
        {
            var customerId = GetCustomerId();

            var cartItems = _context.Carts
                .Where(c => c.CustomerId == customerId)
                .ToList();

            if (cartItems.Count == 0)
            {
                return RedirectToAction(nameof(Cart));
            }

            order.OrderDate = DateTime.Now;
            order.CustomerId = User.Identity!.Name!;

            order.OrderTotal = cartItems.Sum(
                c => c.Quantity * c.Price);

            ModelState.Remove("CustomerId");

            if (!ModelState.IsValid)
            {
                return View(order);
            }

            order.OrderDetails = cartItems.Select(c =>
                new OrderDetail
                {
                    ProductId = c.ProductId,
                    Quantity = c.Quantity,
                    Price = c.Price
                }).ToList();

            order.PaymentAttemptId = Guid.NewGuid().ToString();

            HttpContext.Session.SetObject("Order", order);

            return RedirectToAction(nameof(ReviewOrder));
        }

        // Review customer order
        [Authorize]
        [HttpGet]
        public IActionResult ReviewOrder()
        {
            var order = HttpContext.Session
                .GetObject<Order>("Order");

            if (order == null ||
                order.CustomerId != User.Identity?.Name)
            {
                return RedirectToAction(nameof(Checkout));
            }

            return View(order);
        }
    }
}
