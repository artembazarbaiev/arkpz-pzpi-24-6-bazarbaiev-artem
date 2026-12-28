#pragma once
// Local build only. Copy to SmartScale/Private.h, never publish this file with credentials.
#define DIRECT_HTTPS 1
#define WIFI_NAME "YOUR_SSID"
#define WIFI_PASSWORD "YOUR_WIFI_PASSWORD"
#define ENDPOINT "https://scale.example.org/api/readings"
#define DEVICE_KEY "REPLACE_WITH_DEVICE_KEY"
static const char ROOT_CA[] = R"PEM(-----BEGIN CERTIFICATE-----
REPLACE_WITH_ACTUAL_CA_PEM
-----END CERTIFICATE-----
)PEM";
