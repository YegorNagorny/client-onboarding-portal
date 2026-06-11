using Backend.Models;

namespace Backend.Services.Email;

/// <summary>
/// Sends transactional emails triggered by registration lifecycle events.
///
/// The portal has four customer- or admin-facing notifications:
///  - confirmation of submission (to customer)
///  - notification of new registration (to admin allow-list)
///  - approval of registration (to customer)
///  - rejection of registration with reason (to customer)
///
/// Implementations should be idempotent / safe-to-retry and must NEVER throw
/// from controller code paths that would otherwise succeed — callers wrap
/// these in a try/catch and log failures.
/// </summary>
public interface IEmailService
{
    Task SendCustomerConfirmationAsync(Customer customer, CancellationToken cancellationToken = default);
    Task SendAdminNotificationAsync(Customer customer, CancellationToken cancellationToken = default);
    Task SendApprovalAsync(Customer customer, CancellationToken cancellationToken = default);
    Task SendRejectionAsync(Customer customer, CancellationToken cancellationToken = default);
}
