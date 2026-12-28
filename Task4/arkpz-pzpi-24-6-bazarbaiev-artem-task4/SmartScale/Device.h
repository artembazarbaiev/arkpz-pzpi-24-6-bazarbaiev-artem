#pragma once
#include <Arduino.h>
#include <Wire.h>
#include <HX711.h>
#include <Adafruit_SSD1306.h>
#include <Preferences.h>
#include <WiFi.h>
#include <WiFiClientSecure.h>
#include <HTTPClient.h>
#include "ScaleCore.h"
#if __has_include("Private.h")
#include "Private.h"
#else
#define DIRECT_HTTPS 0
#endif

namespace device {
using namespace smart;
constexpr int TARE = 25, UNIT = 26, SEND = 27;
Adafruit_SSD1306 oled(128, 64, &Wire, -1);
HX711 cellA, cellB;
Preferences store;
Settings settings;
Filter filter;
Outbox box;
State state = State::Collecting;
long rawA = 0, rawB = 0;
bool screen = false, sampled = false, online = true, storage = false;
char session[37] = {}, record[37] = {};
unsigned long baseUtc = 0, armedAt = 0, lastSample = 0, lastPost = 0;
String notice = "ZERO / UNIT / SAVE";

bool fresh() { return sampled && millis() - lastSample < 2000; }
void say(const String& text) { notice = text; Serial.println(text); }
void saveSettings() {
    filter.clear();
    state = State::Collecting;
    if (store.putBytes("cfg", &settings, sizeof settings) != sizeof settings) say("SAVE ERROR");
    else say(String("Limit ") + String(settings.tolerance, 2) + (settings.pounds ? " lb display" : " kg display"));
}

void confirm(const char* id, int status) {
    Outbox copy = box;
    if (!copy.acknowledge(id, status)) { say("NOT ACKNOWLEDGED"); return; }
    if (!store.remove("pending")) { say("STORAGE ERROR"); return; }
    box = copy;
    say("SENT");
}

void capture() {
    if (box.pending()) { Serial.println(box.body); return; }
    if (!fresh() || state != State::Ready) { say("WAIT FOR STABLE"); return; }
    if (!session[0]) { say("ARM FIRST"); return; }
    unsigned long elapsed = (millis() - armedAt) / 1000;
    if (elapsed > 590) { session[0] = 0; say("SESSION EXPIRED"); return; }
    Outbox next;
    if (!next.make(session, record, filter.kg, baseUtc + elapsed)) { say("INVALID"); return; }
    if (store.putBytes("pending", &next, sizeof next) != sizeof next) { say("STORAGE ERROR"); return; }
    box = next;
    filter.lock();
    state = State::Locked;
    session[0] = 0;
    say("QUEUED");
    Serial.println(box.body);
    lastPost = millis() - 15000;
}

void command(String line) {
    line.trim();
    if (line == "UNIT") { settings.pounds = !settings.pounds; saveSettings(); }
    else if (line == "ZERO" && fresh()) {
        settings.zeroA = rawA;
        settings.zeroB = rawB;
        saveSettings();
    } else if (line.startsWith("CAL ") && fresh()) {
        char side = 0, extra;
        double kg = 0;
        if (sscanf(line.c_str(), "CAL %c %lf %c", &side, &kg, &extra) == 2 &&
            (side == 'A' || side == 'B') &&
            settings.calibrate(side == 'B', side == 'B' ? rawB : rawA, kg)) saveSettings();
        else say("BAD REFERENCE");
    } else if (line.startsWith("LIMIT ")) {
        double value;
        char extra;
        if (sscanf(line.c_str(), "LIMIT %lf %c", &value, &extra) == 1 && settings.setLimit(value)) saveSettings();
        else say("BAD LIMIT");
    } else if (line.startsWith("ARM ")) {
        char sid[37], rid[37], extra;
        unsigned long utc;
        if (box.pending()) { say("QUEUE FULL"); return; }
        if (sscanf(line.c_str(), "ARM %36s %36s %lu %c", sid, rid, &utc, &extra) != 3 ||
            !uuid(sid) || !uuid(rid) || utc < 1700000000UL || utc > 2147483000UL) {
            say("BAD SESSION"); return;
        }
        strcpy(session, sid);
        strcpy(record, rid);
        baseUtc = utc;
        armedAt = millis();
        say(String("ARMED ") + String(session).substring(0, 6));
    } else if (line == "SAVE") capture();
    else if (line == "RETRY") {
        if (box.pending()) { Serial.println(box.body); lastPost = millis() - 15000; }
        else say("QUEUE EMPTY");
    } else if (line.startsWith("ACK ")) {
        char rid[37], extra;
        int code;
        if (sscanf(line.c_str(), "ACK %36s %d %c", rid, &code, &extra) == 2) confirm(rid, code);
        else say("BAD ACK");
    } else if (line == "OFFLINE" || line == "ONLINE") { online = line == "ONLINE"; say(line); }
    else if (line == "STATUS") {
        Serial.printf("A=%ld B=%ld kg=%.3f limit=%.2f display=%s queued=%d\n",
            rawA, rawB, filter.kg, settings.tolerance, settings.pounds ? "lb" : "kg", box.pending());
    } else say("CHECK COMMAND/SENSOR");
}

void deliver() {
#if DIRECT_HTTPS
    if (!online || !box.pending() || WiFi.status() != WL_CONNECTED ||
        millis() - lastPost < 15000 || time(nullptr) < 1700000000) return;
    lastPost = millis();
    WiFiClientSecure tls;
    tls.setCACert(ROOT_CA);
    HTTPClient http;
    if (!http.begin(tls, ENDPOINT)) { say("CHECK URL"); return; }
    http.setTimeout(5000);
    http.addHeader("Content-Type","application/json");
    http.addHeader("X-Key", DEVICE_KEY);
    int status = http.POST(String(box.body));
    String reply = http.getString();
    http.end();
    if ((status == 200 || status == 201) && reply.indexOf(box.id) >= 0) confirm(box.id, status);
    else { say(String("PENDING HTTP ") + status); if (status >= 400 && status < 500) online = false; }
#endif
}

void draw() {
    if (!screen) return;
    const char* labels[] = {"Sampling", "Motion", "Empty", "Overload", "Unload", "Stable"};
    oled.clearDisplay();
    oled.setCursor(0,0);
    oled.setTextSize(1);
    oled.print("SmartScale  ");
    oled.println(fresh() ? labels[int(state)] : "No data");
    oled.setTextSize(2);
    oled.setCursor(0,16);
    if (fresh() && (state == State::Ready || state == State::Locked || state == State::Empty))
        oled.print(settings.display(state == State::Empty ? 0 : filter.kg), 2);
    else oled.print("--");
    oled.println(settings.pounds ? " lb" : " kg");
    oled.setTextSize(1);
    oled.setCursor(0,40);
    oled.print(box.pending() ? "Q:1 " : "Q:0 ");
#if DIRECT_HTTPS
    oled.println(online && WiFi.status() == WL_CONNECTED ? "WiFi" : "Offline");
#else
    oled.println("Serial");
#endif
    oled.setCursor(0,54);
    oled.print(notice.substring(0,21));
    oled.display();
}

void begin() {
    Serial.begin(115200);
    pinMode(TARE, INPUT_PULLUP);
    pinMode(UNIT, INPUT_PULLUP);
    pinMode(SEND, INPUT_PULLUP);
    Wire.begin(21,22);
    screen = oled.begin(SSD1306_SWITCHCAPVCC, 0x3C);
    oled.setTextColor(SSD1306_WHITE);
    cellA.begin(32,33);
    cellB.begin(18,19);
    storage = store.begin("smartscale", false);
    if (store.getBytesLength("cfg") == sizeof settings) store.getBytes("cfg", &settings, sizeof settings);
    if (store.getBytesLength("pending") == sizeof box) store.getBytes("pending", &box, sizeof box);
    if (box.pending()) { filter.lock(); Serial.println(box.body); }
#if DIRECT_HTTPS
    WiFi.begin(WIFI_NAME, WIFI_PASSWORD);
    configTime(0, 0, "pool.ntp.org");
#endif
    Serial.println("ZERO | CAL A 10 | CAL B 10 | LIMIT 0.20 | UNIT | STATUS | ARM ... | SAVE | RETRY | ACK ...");
}

void tick() {
    if (!storage) { say("NVS ERROR"); draw(); delay(1000); return; }
    static String line;
    static bool down[3] = {};
    static unsigned long pressed[3] = {}, rendered = 0;
    const int pins[] = {TARE, UNIT, SEND};
    const char* commands[] = {"ZERO","UNIT","SAVE"};
    if (!fresh()) { filter.clear(); state = State::Collecting; }
    if (cellA.is_ready() && cellB.is_ready()) {
        rawA = cellA.read();
        rawB = cellB.read();
        lastSample = millis();
        sampled = true;
        state = filter.add(rawA, rawB, settings);
    }
    for (int i = 0; i < 3; ++i) {
        bool held = digitalRead(pins[i]) == LOW;
        if (held && !down[i] && millis() - pressed[i] > 200) {
            pressed[i] = millis(); command(commands[i]);
        }
        down[i] = held;
    }
    while (Serial.available()) {
        char ch = Serial.read();
        if (ch == '\n' || ch == '\r') { if (line.length()) command(line); line = ""; }
        else if (line.length() < 150) line += ch;
    }
    if (millis() - rendered > 175) { draw(); rendered = millis(); }
    deliver();
    delay(3);
}
}
