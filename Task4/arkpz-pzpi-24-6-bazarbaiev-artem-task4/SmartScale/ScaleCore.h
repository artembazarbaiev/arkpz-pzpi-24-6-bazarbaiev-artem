#pragma once
#include <cmath>
#include <cstdio>
#include <cstring>
#include <ctime>
#include <cstdint>

namespace smart {
struct Settings {
    long zeroA = 0, zeroB = 0;
    double factorA = 420, factorB = 420;  // Counts per kg for the simulated cells.
    double tolerance = 0.20;
    bool pounds = false;

    bool setLimit(double value) {
        if (!std::isfinite(value) || value < 0.01 || value > 1.0) return false;
        tolerance = value;
        return true;
    }

    bool calibrate(bool second, long raw, double reference) {
        if (!std::isfinite(reference) || reference < 1 || reference > 50) return false;
        double span = double(raw) - (second ? zeroB : zeroA);
        if (std::abs(span) < 1) return false;
        (second ? factorB : factorA) = span / reference;
        return true;
    }

    double display(double kg) const { return pounds ? kg * 2.20462262185 : kg; }
};

enum class State { Collecting, Unstable, Empty, Range, Locked, Ready };
class Filter {
    double samples[10] = {};
    int next = 0, count = 0;
    bool locked = false;
public:
    double kg = 0;
    void clear() { next = count = 0; }
    void lock() { locked = true; clear(); }

    State add(long a, long b, const Settings& s) {
        double left = (double(a) - s.zeroA) / s.factorA;
        double right = (double(b) - s.zeroB) / s.factorB;
        if (!(left >= -0.2 && left <= 50 && right >= -0.2 && right <= 50)) {
            clear();
            return State::Range;
        }
        samples[next] = left + right;
        next = (next + 1) % 10;
        if (count < 10) ++count;
        if (count < 10) return State::Collecting;
        double low = samples[0], high = low, sum = 0;
        for (double value : samples) {
            if (value < low) low = value;
            if (value > high) high = value;
            sum += value;
        }
        if (high - low > s.tolerance + 1e-9) return State::Unstable;
        kg = std::round((sum / 10.0) * 1000.0) / 1000.0;
        if (kg <= 0.2) {
            locked = false;
            return State::Empty;
        }
        return locked ? State::Locked : State::Ready;
    }
};

inline bool uuid(const char* s) {
    if (std::strlen(s) != 36) return false;
    bool nonzero = false;
    for (int i = 0; i < 36; ++i) {
        if (i == 8 || i == 13 || i == 18 || i == 23) {
            if (s[i] != '-') return false;
        } else {
            if (!std::strchr("0123456789abcdefABCDEF", s[i])) return false;
            if (s[i] != '0') nonzero = true;
        }
    }
    return nonzero;
}

// A single durable outbox slot. A retry must reuse every byte, including id and time.
struct Outbox {
    char body[200] = {};
    char id[37] = {};
    bool pending() const { return body[0] != 0; }
    bool make(const char* session, const char* record, double kg, time_t utc) {
        if (pending() || !uuid(session) || !uuid(record) || !(kg > 0.2 && kg <= 100)) return false;
        struct tm stamp = {};
        char iso[25];
#ifdef _WIN32
        if (gmtime_s(&stamp, &utc) != 0) return false;
#else
        if (!gmtime_r(&utc, &stamp)) return false;
#endif
        if (!std::strftime(iso, sizeof iso, "%Y-%m-%dT%H:%M:%SZ", &stamp)) return false;
        std::strcpy(id, record);
        std::snprintf(body, sizeof body,
            "{\"id\":\"%s\",\"weighingId\":\"%s\",\"kg\":%.3f,\"takenUtc\":\"%s\"}",
            record, session, kg, iso);
        return true;
    }
    bool acknowledge(const char* record, int status) {
        if (!pending() || std::strcmp(id, record) != 0 || (status != 200 && status != 201)) return false;
        body[0] = id[0] = 0;
        return true;
    }
};
}
