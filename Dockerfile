# Builds the Clinic360.API project. Build context = the solution folder (where Clinic360.sln is).
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy only what the API needs (it references Clinic360.Core)
COPY Clinic360.Core/ Clinic360.Core/
COPY Clinic360.API/ Clinic360.API/
RUN dotnet restore Clinic360.API/Clinic360.API.csproj
RUN dotnet publish Clinic360.API/Clinic360.API.csproj -c Release -o /app --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /app .

# Render sends traffic to the port in $PORT (10000 by default)
ENV PORT=10000
ENV ASPNETCORE_URLS=http://+:10000
EXPOSE 10000

# Time zone data so "Africa/Johannesburg" resolves on Linux
RUN apt-get update && apt-get install -y --no-install-recommends tzdata && rm -rf /var/lib/apt/lists/*

ENTRYPOINT ["dotnet", "Clinic360.API.dll"]
