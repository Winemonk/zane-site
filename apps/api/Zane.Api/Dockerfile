FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY apps/api/Zane.Domain/Zane.Domain.csproj apps/api/Zane.Domain/
COPY apps/api/Zane.Application/Zane.Application.csproj apps/api/Zane.Application/
COPY apps/api/Zane.Infrastructure/Zane.Infrastructure.csproj apps/api/Zane.Infrastructure/
COPY apps/api/Zane.Api/Zane.Api.csproj apps/api/Zane.Api/
RUN dotnet restore apps/api/Zane.Api/Zane.Api.csproj

COPY apps/api apps/api
RUN dotnet publish apps/api/Zane.Api/Zane.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
ENTRYPOINT ["dotnet", "Zane.Api.dll"]
