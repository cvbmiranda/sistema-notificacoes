FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY ["NotificationWorker.csproj", "."]
RUN dotnet restore "NotificationWorker.csproj"
COPY . .
RUN dotnet build "NotificationWorker.csproj" -c Release -o /app/build
RUN dotnet publish "NotificationWorker.csproj" -c Release -o /app/publish

FROM mcr.microsoft.com/dotnet/runtime:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "NotificationWorker.dll"]