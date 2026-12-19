// Windows x64. Keep the SDK's worker threads out of the Unity runtime.
#include "bytertc_engine.h"
#include "bytertc_room_event_handler.h"
#include <mutex>
#include <deque>
#include <string>
#include <cstring>
using namespace bytertc;
namespace {
constexpr auto bot = "ParkShop";
IRTCEngine* engine = nullptr;
IRTCRoom* room = nullptr;
struct Event { int kind, code; std::string bytes; };
std::mutex gate;
std::deque<Event> events;
void post(int kind, int code=0, const uint8_t* bytes=nullptr, int size=0) {
    std::lock_guard<std::mutex> lock(gate);
    if (events.size() >= 128) events.pop_front();
    events.push_back({kind, code, bytes ? std::string((const char*)bytes,size) : ""});
}
bool merchant(const char* uid) { return uid && !strcmp(uid,bot); }
struct Callbacks final : IRTCEngineEventHandler, IRTCRoomEventHandler {
    void onError(int code) override { post(-1,code); }
    void onRoomStateChanged(const char*,const char*,int code,const char*) override {
        if(code<=0) post(code==0?1:-1,code);
    }
    void onUserPublishStreamAudio(const char*,const StreamInfo& info,bool on) override {
        if(on && merchant(info.user_id)) post(2);
    }
    void onUserLeave(const char* uid,UserOfflineReason) override {
        if(merchant(uid)) post(-1,-201);
    }
    void onUserMessageSendResult(int64_t,int error) override { if(error) post(-1,error); }
    void packet(const char* uid,int n,const uint8_t* p) {
        if(!p || n<8 || n>65536) return;
        if(!memcmp(p,"subv",4) || (merchant(uid) && !memcmp(p,"tool",4))) post(3,0,p,n);
    }
    void onRoomBinaryMessageReceived(const char* u,int n,const uint8_t* p) override {packet(u,n,p);}
    void onUserBinaryMessageReceived(const char* u,int n,const uint8_t* p) override {packet(u,n,p);}
    void onRoomBinaryMessageReceived(int64_t,const char* u,const uint8_t* p,int n) override {packet(u,n,p);}
    void onUserBinaryMessageReceived(int64_t,const char* u,const uint8_t* p,int n) override {packet(u,n,p);}
} callbacks;
}
#define API extern "C" __declspec(dllexport)
API int ParkRead(int* code, uint8_t* buffer, int* count) {
    std::lock_guard<std::mutex> lock(gate);
    if(events.empty()) return 0;
    const auto& e=events.front();
    int k=e.kind;
    *code=e.code;
    *count=(int)e.bytes.size();
    if(*count) memcpy(buffer,e.bytes.data(),*count);
    events.pop_front();
    return k;
}
API void ParkClose(){
    if(room){room->leaveRoom(); room->destroy(); room=nullptr;}
    if(engine){IRTCEngine::destroyRTCEngine(); engine=nullptr;}
    std::lock_guard<std::mutex> lock(gate);
    events.clear();
}
API int ParkOpen(const char* app,const char* rid,const char* token,const char* logs,int synthetic) {
    if(engine) return -101;
    LogConfig log{};
    log.log_path=logs;
    IRTCEngine::setLogConfig(log);
    EngineConfig cfg{};
    cfg.app_id=app;
    engine=IRTCEngine::createRTCEngine(cfg,&callbacks);
    if(!engine) return -102;
    room=engine->createRTCRoom(rid);
    if(!room || room->setRTCRoomEventHandler(&callbacks)!=0) return -103;
    if(synthetic){
        if(engine->setAudioSourceType(kAudioSourceTypeExternal)!=0) return -104;
    }else if(engine->startAudioCapture()!=0) return -105;
    RTCRoomConfig rc{};
    rc.is_auto_publish_video=false;
    rc.is_auto_subscribe_video=false;
    UserInfo user{};
    user.uid="Explorer";
    return room->joinRoom(token,user,true,rc);
}
API int ParkSend(const uint8_t* bytes,int n){
    return room && room->sendUserBinaryMessage(bot,n,bytes)>=0 ? 0 : -1;
}
// Test input only: one 10 ms block of 16 kHz mono PCM, no microphone.
API int ParkPush(uint8_t* pcm){
    if(!engine)return -1;
    AudioFrameBuilder b{};
    b.sample_rate=kAudioSampleRate16000;
    b.channel=kAudioChannelMono;
    b.data=pcm;
    b.data_size=320;
    auto frame=buildAudioFrame(b);
    if(!frame)return -2;
    int result=engine->pushExternalAudioFrame(frame);
    frame->release();
    return result;
}
