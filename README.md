# SysIntegration.Synopse.Andra
Requires: .NET 10 SDK and Docker Desktop with Docker Compose. -all commands should be executed from the repository root.

### Start the infrastructure
docker compose up -d
docker compose ps (verify all containers are running)

Wait until containers are healthy to start the services.

### Start the microservices
Open two terminals.

Terminal 1 - payment service: dotnet run --project PaymentService
Terminal 2 - booking service: dotnet run --project BookingService

The database tables and initial ticket inventory are created automatically on first setup.

### Service endpoints
Booking service - localhost:5101
Payment service - localhost:5102
RabbitMQ Management - localhost:15672

RabbitMQ credentials: username - guest
                      password - guest

### Running the tests
With both microservices and all Docker containers running, open a third terminal and write: dotnet test Tests --logger "console:verbosity=normal"

The test suite contains 6 end-to-end integration tests and takes approx. two minutes to complete.