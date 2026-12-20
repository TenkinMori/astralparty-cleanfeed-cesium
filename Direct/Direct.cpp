#include <winsock2.h>
#include "gpu.h"
#include <d3dcompiler.h>
#include <filesystem>
#include <fstream>
#include <regex>
#include <vector>
#include <atomic>
#include <thread>
#include <algorithm>
#include <cstring>
namespace fs=std::filesystem;
static std::atomic<bool> closing{false};
static HWND window;
static bool bench,hidden;
struct Socket {
 SOCKET s=INVALID_SOCKET;
 ~Socket(){if(s!=INVALID_SOCKET)closesocket(s);}
 void read(void* data,int len){
  char* p=(char*)data;
  while(len>0&&!closing){
   int n=recv(s,p,len,0);if(n<=0)throw std::runtime_error("Stream closed or timed out");
   len-=n;p+=n;
  }
  if(closing)throw std::runtime_error("Closed");
 }
};
static ComPtr<ID3DBlob> shader(const char* code,const char* target){
 ComPtr<ID3DBlob> b,err;
 HRESULT hr=D3DCompile(code,strlen(code),nullptr,nullptr,nullptr,"main",target,0,0,&b,&err);
 if(FAILED(hr)&&err)fprintf(stderr,"%s",(char*)err->GetBufferPointer());
 ok(hr);return b;
}
struct Renderer:GPU{
 ComPtr<IDXGISwapChain> swap;
 ComPtr<ID3D11VertexShader> vs;
 ComPtr<ID3D11PixelShader> ps[2][2];
 ComPtr<ID3D11Texture2D> texture,output;
 ComPtr<ID3D11RenderTargetView> rtv;
 ComPtr<ID3D11ShaderResourceView> view;
 int width=0,height=0;
 bool packed=false;
 Renderer(){
  auto v=shader("float4 main(uint i:SV_VertexID):SV_Position{return float4(i==2?3:-1,i==1?3:-1,0,1);}","vs_5_0");
  ok(d->CreateVertexShader(v->GetBufferPointer(),v->GetBufferSize(),nullptr,&vs));
  c->VSSetShader(vs.Get(),nullptr,0);c->IASetPrimitiveTopology(D3D11_PRIMITIVE_TOPOLOGY_TRIANGLELIST);
  for(int fmt=0;fmt<2;fmt++)for(int flip=0;flip<2;flip++){
   std::string src=fmt?"Texture2D<uint> t;":"Texture2D<float4> t;";
   src+="float4 main(float4 p:SV_Position):SV_Target{int2 q=int2(p.xy);";
   if(flip)src+="uint w,h;t.GetDimensions(w,h);q.y=int(h)-1-q.y;";
   src+=fmt?"uint a=t.Load(int3(q,0));return float4(float3(a>>11,(a>>5)&63,a&31)/float3(31,63,31),1);}":"return float4(t.Load(int3(q,0)).rgb,1);}";
   auto b=shader(src.c_str(),"ps_5_0");
   ok(d->CreatePixelShader(b->GetBufferPointer(),b->GetBufferSize(),nullptr,&ps[fmt][flip]));
  }
 }
 void resize(int w,int h,bool rgb){
  c->OMSetRenderTargets(0,nullptr,nullptr);rtv.Reset();output.Reset();view.Reset();texture.Reset();
  width=w;height=h;packed=rgb;
  if(!bench)PostMessageW(window,WM_APP+1,w,h);
  D3D11_TEXTURE2D_DESC t={(UINT)w,(UINT)h,1,1,rgb?DXGI_FORMAT_R16_UINT:DXGI_FORMAT_B8G8R8A8_UNORM,{1,0},D3D11_USAGE_DEFAULT,D3D11_BIND_SHADER_RESOURCE,0,0};
  ok(d->CreateTexture2D(&t,nullptr,&texture));ok(d->CreateShaderResourceView(texture.Get(),nullptr,&view));
  t.Format=DXGI_FORMAT_B8G8R8A8_UNORM;t.BindFlags=D3D11_BIND_RENDER_TARGET;
  if(bench)ok(d->CreateTexture2D(&t,nullptr,&output));
  else{
   if(!swap){
    ComPtr<IDXGIDevice> gd;ComPtr<IDXGIAdapter> a;ComPtr<IDXGIFactory> f;
    ok(d.As(&gd));ok(gd->GetAdapter(&a));ok(a->GetParent(IID_PPV_ARGS(&f)));
    DXGI_SWAP_CHAIN_DESC sc{};sc.BufferDesc.Width=w;sc.BufferDesc.Height=h;sc.BufferDesc.Format=t.Format;
    sc.SampleDesc.Count=1;sc.BufferUsage=DXGI_USAGE_RENDER_TARGET_OUTPUT;sc.BufferCount=2;
    sc.OutputWindow=window;sc.Windowed=TRUE;sc.SwapEffect=DXGI_SWAP_EFFECT_FLIP_DISCARD;
    ok(f->CreateSwapChain(d.Get(),&sc,&swap));f->MakeWindowAssociation(window,DXGI_MWA_NO_ALT_ENTER);
   }else ok(swap->ResizeBuffers(2,w,h,t.Format,0));
   ok(swap->GetBuffer(0,IID_PPV_ARGS(&output)));
  }
  ok(d->CreateRenderTargetView(output.Get(),nullptr,&rtv));
  D3D11_VIEWPORT vp={0,0,(float)w,(float)h,0,1};c->RSSetViewports(1,&vp);
 }
 void draw(int x,int y,const void* data){
  if(abs(x)!=width||abs(y)!=height||(x<0)!=packed)resize(abs(x),abs(y),x<0);
  c->UpdateSubresource(texture.Get(),0,nullptr,data,width*(packed?2:4),0);
  c->PSSetShader(ps[packed][y>0].Get(),nullptr,0);
  c->PSSetShaderResources(0,1,view.GetAddressOf());c->OMSetRenderTargets(1,rtv.GetAddressOf(),nullptr);
  c->Draw(3,0);
  ID3D11ShaderResourceView* none=nullptr;c->PSSetShaderResources(0,1,&none);
  if(bench)c->Flush();else if(FAILED(swap->Present(0,0)))throw std::runtime_error("Present failed");
 }
 unsigned pixel(){
  D3D11_TEXTURE2D_DESC t{};output->GetDesc(&t);t.Usage=D3D11_USAGE_STAGING;t.BindFlags=0;t.CPUAccessFlags=D3D11_CPU_ACCESS_READ;
  ComPtr<ID3D11Texture2D> a;ok(d->CreateTexture2D(&t,nullptr,&a));c->CopyResource(a.Get(),output.Get());
  D3D11_MAPPED_SUBRESOURCE m;ok(c->Map(a.Get(),0,D3D11_MAP_READ,0,&m));unsigned value=*(unsigned*)m.pData;c->Unmap(a.Get(),0);return value;
 }
};
static void run(fs::path file){
 Renderer renderer;
 std::ifstream in(file,std::ios::binary);
 if(!in)throw std::runtime_error("Open viewer.html failed");
 std::string html(65536,0);in.read(html.data(),html.size());html.resize((size_t)in.gcount());
 std::smatch match;
 if(!std::regex_search(html,match,std::regex(R"(http://127\.0\.0\.1:([0-9]{1,5})/([0-9a-f]{32})\.jpg\?)")))throw std::runtime_error("Invalid viewer file");
 int port=std::stoi(match[1]);if(port<1||port>65535)throw std::runtime_error("Bad port");
 Socket sock;sock.s=socket(AF_INET,SOCK_STREAM,0);
 sockaddr_in addr{};addr.sin_family=AF_INET;addr.sin_addr.s_addr=htonl(INADDR_LOOPBACK);addr.sin_port=htons((unsigned short)port);
 int buffer=4*1024*1024;setsockopt(sock.s,SOL_SOCKET,SO_RCVBUF,(char*)&buffer,sizeof(buffer));
 DWORD timeout=2500;setsockopt(sock.s,SOL_SOCKET,SO_RCVTIMEO,(char*)&timeout,sizeof(timeout));
 if(connect(sock.s,(sockaddr*)&addr,sizeof(addr)))throw std::runtime_error("Start the game first");
 std::string request="GET /"+match[2].str()+".stream?viewer HTTP/1.1\r\nHost: 127.0.0.1:"+std::to_string(port)+"\r\nConnection: close\r\n\r\n";
 if(send(sock.s,request.data(),(int)request.size(),0)!=(int)request.size())throw std::runtime_error("Request failed");
 std::string header;
 while(header.size()<4096 && header.find("\r\n\r\n")==std::string::npos){char ch;sock.read(&ch,1);header+=ch;}
 if(header.find("HTTP/1.1 200 ")!=0)throw std::runtime_error("No raw stream");
 std::vector<unsigned char> data;
 int count=0,total=0;Clock::time_point start{},base{};
 while(!closing){
  int a[4];sock.read(a,16);
  if(a[0]!=0x31464341||!a[1]||!a[2]||a[1]<-2560||a[1]>2560||a[2]<-1440||a[2]>1440)throw std::runtime_error("Invalid frame or JPEG mode");
  int len=abs(a[1]*a[2])*(a[1]<0?2:4);data.resize(len);sock.read(data.data(),len);
  renderer.draw(a[1],a[2],data.data());
  auto now=Clock::now();
  if(!total++){start=base=now;timeout=850;setsockopt(sock.s,SOL_SOCKET,SO_RCVTIMEO,(char*)&timeout,sizeof(timeout));continue;}
  count++;
  double sec=std::chrono::duration<double>(now-start).count();
  if(sec>=1){
   printf("%dx%d %s %.1f FPS\n",abs(a[1]),abs(a[2]),a[1]<0?"RGB565":"BGRA32",count/sec);fflush(stdout);
   count=0;start=now;
  }
  if(hidden && now-base>=std::chrono::seconds(4)){printf("hidden swapchain PASS\n");return;}
  if(bench && now-base>=std::chrono::seconds(4)){
   auto pix=renderer.pixel();
   printf("4s average %.1f FPS, top-left %08x\n",(total-1)/std::chrono::duration<double>(Clock::now()-base).count(),pix);return;
  }
 }
}
static LRESULT CALLBACK proc(HWND h,UINT m,WPARAM w,LPARAM l){
 if(m==WM_APP+1){
  SetWindowPos(h,HWND_BOTTOM,0,0,(int)w,(int)l,SWP_NOACTIVATE);return 0;
 }
 if(m==WM_CLOSE||m==WM_APP||(m==WM_HOTKEY&&w==42)){closing=true;ShowWindow(h,SW_HIDE);PostQuitMessage(0);return 0;}
 return DefWindowProcW(h,m,w,l);
}
int wmain(int argc,wchar_t** argv){
 hidden=argc>2 && !wcscmp(argv[2],L"--hidden");
 bench=argc>2 && !wcscmp(argv[2],L"--bench");
 fs::path file=argc>1?fs::path(argv[1]):fs::path(argv[0]).parent_path()/L"viewer.html";
 if(argc==1&&!fs::exists(file))file=L"D:/steam/steamapps/common/Astral Party/8vJXn6CN/AstralParty_ModLoader/mods/AstralCleanFeed/viewer.html";
 if(FindWindowW(L"AstralDirect",L"Astral Clean Feed Direct"))return 5;
 WSADATA wd;if(WSAStartup(MAKEWORD(2,2),&wd))return 2;
 if(!bench){
  SetProcessDPIAware();
  WNDCLASSW wc{};wc.lpfnWndProc=proc;wc.hInstance=GetModuleHandleW(nullptr);wc.lpszClassName=L"AstralDirect";wc.hbrBackground=(HBRUSH)GetStockObject(BLACK_BRUSH);wc.hCursor=LoadCursor(nullptr,IDC_ARROW);
  if(!RegisterClassW(&wc))return 3;
  HWND owner=CreateWindowExW(WS_EX_TOOLWINDOW,L"STATIC",L"",WS_POPUP,0,0,1,1,nullptr,nullptr,wc.hInstance,nullptr);
  if(!owner)return 4;
  // OBS skips SW_HIDE and tool windows. Keep only the owner hidden.
  window=CreateWindowExW(WS_EX_LAYERED|WS_EX_TRANSPARENT|WS_EX_NOACTIVATE,
   wc.lpszClassName,L"Astral Clean Feed Direct",WS_POPUP,0,0,1280,720,owner,nullptr,wc.hInstance,nullptr);
  if(!window||!SetLayeredWindowAttributes(window,0,0,LWA_ALPHA))return 4;
  RegisterHotKey(window,42,MOD_CONTROL|MOD_ALT|MOD_NOREPEAT,VK_F9);
  SetWindowPos(window,HWND_BOTTOM,0,0,1280,720,SWP_NOACTIVATE|SWP_SHOWWINDOW);
 }
 int result=0;
 std::thread worker([&]{
  try{run(file);}catch(const std::exception& e){if(!closing){fprintf(stderr,"%s\n",e.what());result=1;}}
  if(window)PostMessageW(window,WM_APP,0,0);
 });
 if(!bench){MSG msg{};while(GetMessageW(&msg,nullptr,0,0)>0){TranslateMessage(&msg);DispatchMessageW(&msg);}}
 worker.join();if(window){UnregisterHotKey(window,42);DestroyWindow(window);}WSACleanup();return result;
}



