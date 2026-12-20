#include <windows.h>
#include <d3d11.h>
#include <wrl/client.h>
#include <chrono>
#include <cstdio>
#include <stdexcept>
using Microsoft::WRL::ComPtr;
using Clock=std::chrono::steady_clock;
inline void ok(HRESULT h){
 if(h!=S_OK){fprintf(stderr,"HRESULT %08x\n",unsigned(h));throw std::runtime_error("D3D11");}
}
struct GPU {
 ComPtr<ID3D11Device> d;
 ComPtr<ID3D11DeviceContext> c;
 GPU(){ok(D3D11CreateDevice(nullptr,D3D_DRIVER_TYPE_HARDWARE,nullptr,0,nullptr,0,D3D11_SDK_VERSION,&d,nullptr,&c));}
};
