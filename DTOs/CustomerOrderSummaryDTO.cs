namespace OrderManagementAPI.DTOs
{
    public class CustomerOrderSummaryDTO
    {
        public int CustomerId { get; set; }
        public int OrderCount { get; set; }
        public decimal TotalAmount { get; set; }
        public decimal AverageOrderAmount { get; set; }
        public decimal HighestOrderAmount { get; set; }
    }
}
