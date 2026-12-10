namespace OrderManagementAPI.DTOs
{
    public class OrderStatusSummaryDTO
    {
        public string Status { get; set; } = string.Empty;
        public int OrderCount { get; set; }
        public decimal TotalAmount { get; set; }
    }
}
