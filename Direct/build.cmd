@echo off
cl /nologo /O2 /MT /EHsc /std:c++17 /utf-8 Direct.cpp /link /out:..\AstralParty_Capture.exe /subsystem:windows /entry:wmainCRTStartup d3d11.lib dxgi.lib user32.lib gdi32.lib ws2_32.lib d3dcompiler.lib
