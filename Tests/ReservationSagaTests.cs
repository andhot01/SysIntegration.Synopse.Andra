
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Npgsql;
using Xunit;

namespace Tests;

public class ReservationSagaTests : IAsyncLifetime
{
    private readonly HttpClient _booking = new()
    {
        BaseAddress = new Uri("http://localhost:5101/")
    };

    private readonly HttpClient _payment = new()
    {
        BaseAddress = new Uri("http://localhost:5102/")
    };

    private const string BookingConnection =
        "Host=localhost;Port=5433;Database=bookingdb;Username=postgres;Password=postgres";

    private const string PaymentConnection =
        "Host=localhost;Port=5434;Database=paymentdb;Username=postgres;Password=postgres";

    public async Task InitializeAsync()
    {
        await ResetDatabaseAsync(
            BookingConnection,
            """
            BEGIN;
            DELETE FROM "Reservations";
            UPDATE "TicketInventories"
            SET "AvailableTickets" = "TotalTickets";
            COMMIT;
            """);

        await ResetDatabaseAsync(
            PaymentConnection,
            """
            DELETE FROM "Payments";
            """);
    }

    public Task DisposeAsync()
    {
        _booking.Dispose();
        _payment.Dispose();

        return Task.CompletedTask;
    }

    // Test 1: Successful payment

    [Fact]
    public async Task SuccessfulPayment_ConfirmsReservation()
    {
        var id = await ReserveAsync("customer-a", 2);

        await WaitForPaymentStatusAsync(id, "Pending");
        await CompletePaymentAsync(id, "succeed");

        await WaitForReservationStatusAsync(id, "Confirmed");
        await WaitForPaymentStatusAsync(id, "Succeeded");

        Assert.Equal(0, await GetAvailableTicketsAsync());
    }

    // Test 2: Failed payment

    [Fact]
    public async Task FailedPayment_ReleasesTickets()
    {
        var id = await ReserveAsync("customer-a", 2);

        await WaitForPaymentStatusAsync(id, "Pending");
        await CompletePaymentAsync(id, "fail");

        await WaitForReservationStatusAsync(id, "Cancelled");
        await WaitForPaymentStatusAsync(id, "Failed");

        Assert.Equal(2, await GetAvailableTicketsAsync());
    }

    // Test 3: Concurrent reservations

    [Fact]
    public async Task ConcurrentReservations_PreventOverselling()
    {
        var requestA = _booking.PostAsJsonAsync(
            "api/reservations",
            new
            {
                customerId = "customer-a",
                ticketQuantity = 2
            });

        var requestB = _booking.PostAsJsonAsync(
            "api/reservations",
            new
            {
                customerId = "customer-b",
                ticketQuantity = 2
            });

        var responses = await Task.WhenAll(requestA, requestB);

        Assert.Single(responses.Where(
            r => r.StatusCode == HttpStatusCode.Created));

        Assert.Single(responses.Where(
            r => r.StatusCode == HttpStatusCode.Conflict));

        Assert.Equal(0, await GetAvailableTicketsAsync());

        var successfulResponse = responses.Single(
            r => r.StatusCode == HttpStatusCode.Created);

        var reservation = await successfulResponse.Content
            .ReadFromJsonAsync<JsonElement>();

        var id = reservation.GetProperty("id").GetGuid();

        await WaitForPaymentStatusAsync(id, "Pending");
        await CompletePaymentAsync(id, "succeed");
        await WaitForReservationStatusAsync(id, "Confirmed");
    }

    // Test 4: Reservation expiration

    [Fact]
    public async Task ExpiredReservation_ReleasesTickets()
    {
        var id = await ReserveAsync("customer-a", 2);

        await WaitForPaymentStatusAsync(id, "Pending");

        Assert.Equal(0, await GetAvailableTicketsAsync());

        await WaitForReservationStatusAsync(
            id, "Expired", 45);

        Assert.Equal(2, await GetAvailableTicketsAsync());
    }

    // Test 5: Late payment compensation

    [Fact]
    public async Task LatePayment_TriggersRefund()
    {
        var customerA = await ReserveAsync("customer-a", 2);

        await WaitForPaymentStatusAsync(customerA, "Pending");

        await WaitForReservationStatusAsync(
            customerA, "Expired", 45);

        Assert.Equal(2, await GetAvailableTicketsAsync());

        var customerB = await ReserveAsync("customer-b", 2);

        await WaitForPaymentStatusAsync(customerB, "Pending");
        await CompletePaymentAsync(customerB, "succeed");

        await WaitForReservationStatusAsync(
            customerB, "Confirmed");

        // Customer A's payment arrives after expiration.

        await CompletePaymentAsync(customerA, "succeed");

        await WaitForReservationStatusAsync(
            customerA, "Refunded");

        await WaitForPaymentStatusAsync(
            customerA, "Refunded");

        await WaitForPaymentStatusAsync(
            customerB, "Succeeded");

        await WaitForReservationStatusAsync(
            customerB, "Confirmed");

        Assert.Equal(0, await GetAvailableTicketsAsync());
    }

    // Test 6: Duplicate payment responses

    [Fact]
    public async Task DuplicatePaymentResponse_DoesNotChangeOutcome()
    {
        var id = await ReserveAsync("customer-a", 2);

        await WaitForPaymentStatusAsync(id, "Pending");

        await CompletePaymentAsync(id, "fail");
        await WaitForReservationStatusAsync(id, "Cancelled");

        Assert.Equal(2, await GetAvailableTicketsAsync());

        // Repeated failure republishes the payment event.

        await CompletePaymentAsync(id, "fail");

        await Task.Delay(2000);

        await WaitForReservationStatusAsync(id, "Cancelled");
        await WaitForPaymentStatusAsync(id, "Failed");

        // Tickets must not be released a second time.

        Assert.Equal(2, await GetAvailableTicketsAsync());
    }

    // Helper methods

    private static async Task ResetDatabaseAsync(
        string connectionString,
        string sql)
    {
        await using var connection =
            new NpgsqlConnection(connectionString);

        await connection.OpenAsync();

        await using var command =
            new NpgsqlCommand(sql, connection);

        await command.ExecuteNonQueryAsync();
    }

    private async Task<Guid> ReserveAsync(
        string customerId,
        int ticketQuantity)
    {
        var response = await _booking.PostAsJsonAsync(
            "api/reservations",
            new { customerId, ticketQuantity });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var reservation = await response.Content
            .ReadFromJsonAsync<JsonElement>();

        return reservation.GetProperty("id").GetGuid();
    }

    private async Task CompletePaymentAsync(
        Guid reservationId,
        string outcome)
    {
        var response = await _payment.PostAsync(
            $"api/payments/{reservationId}/{outcome}",
            null);

        response.EnsureSuccessStatusCode();
    }

    private async Task<int> GetAvailableTicketsAsync()
    {
        var inventory = await _booking
            .GetFromJsonAsync<JsonElement>(
                "api/reservations/inventory");

        return inventory
            .GetProperty("availableTickets")
            .GetInt32();
    }

    private Task WaitForReservationStatusAsync(
        Guid id,
        string expectedStatus,
        int timeoutSeconds = 10)
    {
        return WaitForStatusAsync(
            _booking,
            $"api/reservations/{id}",
            expectedStatus,
            timeoutSeconds);
    }

    private Task WaitForPaymentStatusAsync(
        Guid id,
        string expectedStatus,
        int timeoutSeconds = 10)
    {
        return WaitForStatusAsync(
            _payment,
            $"api/payments/{id}",
            expectedStatus,
            timeoutSeconds);
    }

    private static async Task WaitForStatusAsync(
        HttpClient client,
        string path,
        string expectedStatus,
        int timeoutSeconds)
    {
        var deadline = DateTimeOffset.UtcNow
            .AddSeconds(timeoutSeconds);

        string? actualStatus = null;

        while (DateTimeOffset.UtcNow < deadline)
        {
            using var response = await client.GetAsync(path);

            if (response.IsSuccessStatusCode)
            {
                var result = await response.Content
                    .ReadFromJsonAsync<JsonElement>();

                actualStatus = result
                    .GetProperty("status")
                    .GetString();

                if (actualStatus == expectedStatus)
                    return;
            }
            else if (response.StatusCode != HttpStatusCode.NotFound)
            {
                response.EnsureSuccessStatusCode();
            }

            await Task.Delay(250);
        }

        Assert.True(false,
            $"Expected status '{expectedStatus}' for '{path}', " +
            $"but last observed status was '{actualStatus ?? "Not found"}'.");
    }
}
