# Build stage
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy project files first for better Docker layer caching
COPY ["BankingManagementSystem.Core/BankingManagementSystem.Core.csproj", "BankingManagementSystem.Core/"]
COPY ["BankingManagementSystem.Infrastructure/BankingManagementSystem.Infrastructure.csproj", "BankingManagementSystem.Infrastructure/"]
COPY ["BankingManagementSystem.Web/BankingManagementSystem.Web.csproj", "BankingManagementSystem.Web/"]

# Restore dependencies for the startup project and its referenced projects
RUN dotnet restore "BankingManagementSystem.Web/BankingManagementSystem.Web.csproj"

# Copy the full repository source
COPY . .

# Publish the ASP.NET Core MVC web application in Release configuration
WORKDIR "/src/BankingManagementSystem.Web"
RUN dotnet publish "BankingManagementSystem.Web.csproj" -c Release -o /app/publish --no-restore /p:UseAppHost=false

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app

# Fallback port when PORT is not injected by Render
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_URLS=http://0.0.0.0:8080

EXPOSE 8080

COPY --from=build /app/publish .

# Run as the non-root user provided by the .NET 8 ASP.NET runtime image
USER $APP_UID

ENTRYPOINT ["dotnet", "BankingManagementSystem.Web.dll"]

