FROM gcc:13-bookworm AS sensor
WORKDIR /src
COPY device/bench.cpp ./
COPY device/SmartScale/ScaleCore.h ./SmartScale/
RUN g++ -std=c++14 -O2 -static-libstdc++ -static-libgcc bench.cpp -o /scale

FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY server/SmartScale.csproj ./
RUN dotnet restore
COPY server/ ./
RUN dotnet publish -c Release -o /out --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0
WORKDIR /app
COPY --from=build /out/ ./
COPY --from=sensor /scale /app/scale
ENV ASPNETCORE_URLS=http://+:8080
USER app
ENTRYPOINT ["dotnet","SmartScale.dll"]
