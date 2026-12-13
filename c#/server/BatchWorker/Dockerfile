FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
COPY BatchWorker/ /src/
RUN dotnet publish /src/BatchWorker.csproj -o /out

FROM mcr.microsoft.com/dotnet/runtime:10.0
WORKDIR /app
COPY --from=build /out .
ENTRYPOINT ["dotnet", "BatchWorker.dll"]
