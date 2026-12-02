# NOVA Browser

Windows x64 için NOVA Browser kaynak paketi ve otomatik derleme iş akışı.

## EXE üretimi

1. Depo kök dizinine `NOVA_Browser_GitHub_Windows_Build.zip` dosyasını yükleyin. ZIP'i açmayın; ZIP'in kendisini yükleyin.
2. GitHub > Actions > Build NOVA Browser for Windows bölümünü açın.
3. Run workflow düğmesine basın.
4. İşlem yeşil tik ile tamamlanınca çalışmayı açın; Artifacts bölümünden `NOVA-Browser-Windows-x64` ZIP'ini indirin.

Derleme Windows GitHub Actions üzerinde .NET 10 ile yapılır. Uygulama WebView2 Runtime gerektirir.
