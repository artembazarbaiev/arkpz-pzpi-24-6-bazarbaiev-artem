#include "../SmartScale/ScaleCore.h"
#include <iostream>
#include <cstdlib>
using namespace smart;

int checks = 0;
void verify(bool ok, const char* name) {
    if (!ok) { std::cerr << "FAIL " << name << "\n"; std::exit(1); }
    std::cout << ++checks << " PASS " << name << "\n";
}
State feed(Filter& f, const Settings& cfg, long a, long b) {
    State state = State::Empty;
    for (int i = 0; i < 10; ++i) state = f.add(a, b, cfg);
    return state;
}
int main(int argc, char** argv) {
    Settings cfg;
    Filter filter;
    State state = State::Collecting;
    for (int i = 0; i < 9; ++i) state = filter.add(15120,15120,cfg);
    verify(state == State::Collecting, "9 samples are insufficient");
    verify(filter.add(15120,15120,cfg) == State::Ready && filter.kg == 72, "10 pairs give 72 kg");
    cfg.pounds = true;
    verify(std::abs(cfg.display(filter.kg) - 158.73283) < 0.0001, "lb display");
    verify(filter.add(15204,15120,cfg) == State::Ready && filter.kg == 72.02, "spread 0.20 accepted; mean 72.020");
    verify(filter.add(15205,15120,cfg) == State::Unstable, "spread over 0.20 rejected");
    verify(!cfg.setLimit(0) && !cfg.setLimit(2) && cfg.tolerance == 0.2, "invalid limit preserved");
    verify(cfg.setLimit(0.10) && cfg.tolerance == 0.10, "new limit accepted");
    feed(filter,cfg,15120,15120);
    verify(filter.add(15204,15120,cfg) == State::Unstable, "new limit applied");
    verify(filter.add(21001,0,cfg) == State::Range, "individual overload rejected");
    cfg.zeroA = 100; cfg.zeroB = 200;
    verify(!cfg.calibrate(false,100,10) && !cfg.calibrate(true,4400,0), "invalid reference rejected");
    verify(cfg.calibrate(false,4100,10) && cfg.calibrate(true,5200,10), "separate calibration");
    verify(feed(filter,cfg,14500,18200) == State::Ready && filter.kg == 72, "shifted zero and different slopes");
    filter.lock();
    verify(feed(filter,cfg,14500,18200) == State::Locked, "duplicate blocked");
    verify(feed(filter,cfg,100,200) == State::Empty, "empty platform unlocks");
    verify(feed(filter,cfg,14500,18200) == State::Ready, "ready after unload");
    Outbox q;
    const char* sid = argc==4 ? argv[1] : "11111111-2222-4333-8444-555555555555";
    const char* rid = argc==4 ? argv[2] : "aaaaaaaa-bbbb-4ccc-8ddd-eeeeeeeeeeee";
    time_t utc = argc==4 ? std::atol(argv[3]) : 1800000000;
    verify(!q.make("bad",rid,72,utc), "malformed session rejected");
    verify(q.make(sid,rid,filter.kg,utc), "measurement queued");
    std::string before = q.body;
    verify(!q.make(sid,rid,73,utc) && !q.acknowledge(rid,503) && before==q.body, "queue full and retry identical");
    verify(!q.acknowledge(sid,201) && !q.acknowledge(rid,409), "wrong acknowledgement rejected");
    std::cout << q.body << "\n";
    verify(q.acknowledge(rid,201) && !q.pending(), "created clears slot");
    verify(q.make(sid,rid,72,utc) && q.acknowledge(rid,200), "replay clears slot");
}
