
using OrderManagementAPI.DAL;
using OrderManagementAPI.DTOs;
using OrderManagementAPI.Entities;
using Microsoft.EntityFrameworkCore;

namespace OrderManagementAPI.Services
{
    public class OrderService : IOrderService
    {
        private readonly OrderManagementDbContext _dbContext;
        private readonly ILogger<OrderService> _logger;
        private readonly ICorrelationIdAccessor _correlationIdAccessor;

        public OrderService(
            OrderManagementDbContext dbContext,
            ILogger<OrderService> logger,
            ICorrelationIdAccessor correlationIdAccessor)
        {
            _dbContext = dbContext;
            _logger = logger;
            _correlationIdAccessor = correlationIdAccessor;
        }

        // 1. Create Order
        public async Task<OrderDTO> CreateOrderAsync(CreateOrderDTO dto)
        {
            var correlationId = _correlationIdAccessor.GetCorrelationId();

            _logger.LogInformation(
                "[{CorrelationId}] Creating order for CustomerId {CustomerId} with {ItemCount} items.",
                correlationId,
                dto.CustomerId,
                dto.Items?.Count ?? 0);

            // Validate Customer
            var customer = await _dbContext.Customers.FindAsync(dto.CustomerId);

            if (customer == null)
            {
                _logger.LogWarning(
                    "[{CorrelationId}] CustomerId {CustomerId} not found.",
                    correlationId,
                    dto.CustomerId);

                throw new ArgumentException(
                    $"Customer with id {dto.CustomerId} not found.");
            }

            // Validate Order Items
            if (dto.Items == null || dto.Items.Count == 0)
            {
                _logger.LogWarning(
                    "[{CorrelationId}] No items provided for CustomerId {CustomerId}.",
                    correlationId,
                    dto.CustomerId);

                throw new ArgumentException(
                    "Order must contain at least one item.");
            }

            // Validate Quantity
            if (dto.Items.Any(i => i.Quantity <= 0))
            {
                throw new ArgumentException(
                    "Product quantity must be greater than zero.");
            }

            // Retrieve Product IDs
            var productIds = dto.Items
                .Select(i => i.ProductId)
                .Distinct()
                .ToList();

            // Fetch Active Products
            var products = await _dbContext.Products
                .Where(p => productIds.Contains(p.Id) && p.IsActive)
                .ToListAsync();

            if (products.Count != productIds.Count)
            {
                var missingIds = productIds
                    .Except(products.Select(p => p.Id))
                    .ToList();

                _logger.LogWarning(
                    "[{CorrelationId}] Invalid or inactive products. Missing IDs: {MissingIds}",
                    correlationId,
                    string.Join(", ", missingIds));

                throw new ArgumentException(
                    "One or more products are invalid or not active.");
            }

            // Create Order
            var order = new Order
            {
                CustomerId = dto.CustomerId,
                OrderDate = DateTime.UtcNow,
                Items = new List<OrderItem>()
            };

            decimal total = 0;

            // Create Order Items
            foreach (var itemDto in dto.Items)
            {
                var product = products.Single(
                    p => p.Id == itemDto.ProductId);

                var unitPrice = product.Price;
                var lineTotal = unitPrice * itemDto.Quantity;

                var orderItem = new OrderItem
                {
                    ProductId = product.Id,
                    Quantity = itemDto.Quantity,
                    UnitPrice = unitPrice,
                    LineTotal = lineTotal
                };

                order.Items.Add(orderItem);

                total += lineTotal;

                _logger.LogDebug(
                    "[{CorrelationId}] Added ProductId {ProductId}, Quantity {Quantity}, UnitPrice {UnitPrice}, LineTotal {LineTotal}.",
                    correlationId,
                    product.Id,
                    itemDto.Quantity,
                    unitPrice,
                    lineTotal);
            }

            order.TotalAmount = total;

            _logger.LogInformation(
                "[{CorrelationId}] Calculated total amount: {TotalAmount}",
                correlationId,
                total);

            // Save Order
            try
            {
                _dbContext.Orders.Add(order);

                await _dbContext.SaveChangesAsync();

                _logger.LogInformation(
                    "[{CorrelationId}] Order {OrderId} created successfully.",
                    correlationId,
                    order.Id);

                // Load Customer
                await _dbContext.Entry(order)
                    .Reference(o => o.Customer)
                    .LoadAsync();

                // Load Order Items
                await _dbContext.Entry(order)
                    .Collection(o => o.Items)
                    .LoadAsync();

                // Load Product Navigation Properties
                foreach (var item in order.Items)
                {
                    await _dbContext.Entry(item)
                        .Reference(i => i.Product)
                        .LoadAsync();
                }

                return MapToOrderDto(order);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "[{CorrelationId}] Error saving order for CustomerId {CustomerId}.",
                    correlationId,
                    dto.CustomerId);

                throw;
            }
        }

        // 2. Get Order By ID
        public async Task<OrderDTO?> GetOrderByIdAsync(int id)
        {
            var correlationId = _correlationIdAccessor.GetCorrelationId();

            _logger.LogInformation(
                "[{CorrelationId}] Fetching OrderId {OrderId}.",
                correlationId,
                id);

            var order = await _dbContext.Orders
                .Include(o => o.Customer)
                .Include(o => o.Items)
                    .ThenInclude(i => i.Product)
                .AsNoTracking()
                .SingleOrDefaultAsync(o => o.Id == id);

            if (order == null)
            {
                _logger.LogWarning(
                    "[{CorrelationId}] OrderId {OrderId} not found.",
                    correlationId,
                    id);

                return null;
            }

            _logger.LogDebug(
                "[{CorrelationId}] Order {OrderId} found for CustomerId {CustomerId}.",
                correlationId,
                order.Id,
                order.CustomerId);

            return MapToOrderDto(order);
        }

        // 3. Get Orders For Customer
        public async Task<IEnumerable<OrderDTO>> GetOrdersForCustomerAsync(
            int customerId)
        {
            var correlationId = _correlationIdAccessor.GetCorrelationId();

            _logger.LogInformation(
                "[{CorrelationId}] Fetching orders for CustomerId {CustomerId}.",
                correlationId,
                customerId);

            var orders = await _dbContext.Orders
                .Include(o => o.Customer)
                .Include(o => o.Items)
                    .ThenInclude(i => i.Product)
                .AsNoTracking()
                .Where(o => o.CustomerId == customerId)
                .OrderByDescending(o => o.OrderDate)
                .ThenByDescending(o => o.TotalAmount)
                .ToListAsync();

            _logger.LogInformation(
                "[{CorrelationId}] Found {OrderCount} orders for CustomerId {CustomerId}.",
                correlationId,
                orders.Count,
                customerId);

            return orders.Select(MapToOrderDto).ToList();
        }

        public async Task<CustomerOrderSummaryDTO?> GetCustomerOrderSummaryAsync(int customerId)
        {
            var correlationId = _correlationIdAccessor.GetCorrelationId();

            var orders = await _dbContext.Orders
                .AsNoTracking()
                .Where(o => o.CustomerId == customerId)
                .ToListAsync();

            if (orders.Count == 0)
            {
                _logger.LogWarning(
                    "[{CorrelationId}] No orders available to aggregate for CustomerId {CustomerId}.",
                    correlationId,
                    customerId);

                return null;
            }

            var summary = new CustomerOrderSummaryDTO
            {
                CustomerId = customerId,
                OrderCount = orders.Count,
                TotalAmount = orders.Sum(o => o.TotalAmount),
                AverageOrderAmount = orders.Average(o => o.TotalAmount),
                HighestOrderAmount = orders.Max(o => o.TotalAmount)
            };

            _logger.LogInformation(
                "[{CorrelationId}] Aggregated {OrderCount} orders for CustomerId {CustomerId}. Total: {TotalAmount}, Average: {AverageOrderAmount}, Highest: {HighestOrderAmount}.",
                correlationId,
                summary.OrderCount,
                customerId,
                summary.TotalAmount,
                summary.AverageOrderAmount,
                summary.HighestOrderAmount);

            return summary;
        }

        public async Task<IEnumerable<OrderStatusSummaryDTO>> GetOrderStatusSummaryAsync()
        {
            var correlationId = _correlationIdAccessor.GetCorrelationId();

            var orders = await _dbContext.Orders
                .AsNoTracking()
                .ToListAsync();

            var summary = orders
                .GroupBy(o => o.Status)
                .Select(group => new OrderStatusSummaryDTO
                {
                    Status = group.Key,
                    OrderCount = group.Count(),
                    TotalAmount = group.Sum(o => o.TotalAmount)
                })
                .OrderByDescending(group => group.TotalAmount)
                .ToList();

            _logger.LogInformation(
                "[{CorrelationId}] Aggregated {GroupCount} order status groups.",
                correlationId,
                summary.Count);

            return summary;
        }

        // 4. Helper Method: Entity to DTO Mapping
        private static OrderDTO MapToOrderDto(Order order)
        {
            return new OrderDTO
            {
                Id = order.Id,
                CustomerId = order.CustomerId,
                CustomerName = order.Customer?.FullName ?? string.Empty,
                OrderDate = order.OrderDate,
                TotalAmount = order.TotalAmount,
                Status = order.Status,

                Items = order.Items.Select(i => new OrderItemDTO
                {
                    Id = i.Id,
                    ProductId = i.ProductId,
                    ProductName = i.Product?.Name ?? string.Empty,
                    Quantity = i.Quantity,
                    UnitPrice = i.UnitPrice,
                    LineTotal = i.LineTotal
                }).ToList()
            };
        }
    }
}