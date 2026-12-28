#include "SmartScale/ScaleCore.h"
#include <iostream>
#include <cstdlib>
#include <iomanip>

// Native lab adapter. The ESP32 and this program share the measurement algorithm.
int main(int argc, char** argv) {
    if (argc != 9) return 2;
    smart::Settings config;
    config.pounds = std::atoi(argv[4]) == 1;
    if (!config.setLimit(std::atof(argv[3]))) return 3;
    long a = std::lround(420 * std::atof(argv[1]));
    long b = std::lround(420 * std::atof(argv[2]));
    long delta = std::lround(420 * std::atof(argv[5]));
    smart::Filter filter;
    smart::State state = smart::State::Collecting;
    for (int i = 0; i < 10; i++)
        state = filter.add(a + (i == 9 ? delta : 0), b, config);
    if (state != smart::State::Ready) {
        const char* error = state == smart::State::Range ? "range" :
                            state == smart::State::Empty ? "empty" : "motion";
        std::cout << "{\"state\":\"" << error << "\"}";
        return 0;
    }
    smart::Outbox box;
    if (!box.make(argv[6], argv[7], filter.kg, std::atoll(argv[8]))) return 4;
    std::cout << "{\"state\":\"ready\",\"display\":" << std::fixed << std::setprecision(2)
              << config.display(filter.kg) << ",\"body\":" << box.body << "}";
}
