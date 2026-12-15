# Yaman Cam — Eski (Delphi) / Yeni (Web) Karşılaştırması

Kaynak: `~/Downloads/Yaman` (45 form: .pas/.dfm), `BlgcVW_YONMALIYET` view'ı ve yeni projenin `NewMaster` dalı.
Tarih: 15.12.2026

> **Eksik kaynak:** `SQL Script.txt` boş (0 bayt). Stok/cari hareket hesaplarının temeli
> `spSTOKDETAYHESAP`, `spHESAPDETAYHESAP`, `BlgcVW_STOKDETAY(SP)`, `BlgcVW_HESAPDETAY`, `BlgcVW_STOKURETIM`
> nesnelerinde; bunlar gelmeden B4 ve C bölümündeki bazı ayrıntılar kesinleşmez. Fr3 rapor dosyaları incelendi.

---

## A. Menü / ekran eşlemesi

| Eski menü | Eski form | Yeni ekran | Durum |
|---|---|---|---|
| Sistem › Şifre Değiştir | SifreDegistir | Account/ChangePassword | ✅ |
| Sistem › Kullanıcı Tanımları | Kullanici | AppUsers | ✅ |
| Sistem › Ayarlar | Ayarlar | AppSettings | ✅ (eskide şifreli AYAR tablosu) |
| Sistem › Kullanıcı Log | Log | AppLogs | ✅ |
| Sistem › Tanımlar › Şube / Kdv | SubeTanimlari, KdvTanimlar | AppWorkPlaces, AppVatDefinitions | ✅ |
| Stok › Stoklar | StokKartlari (+StokDetay) | AppStocks (+Detail) | ⚠️ B1 |
| Stok › Tanımlar › Stok Grupları / Birimleri | StokGruplari, StokBirimleri | AppStockGroups, AppStockUnits | ✅ |
| Stok › Tanımlar › **Stok Ek Bilgiler** | StokEkBilgi | — | ❌ B2 |
| Stok › Tanımlar › Üretim Tanımları | StokUretimTanim | AppProductionDefinitions | ✅ |
| Stok İşlemleri › Açılış Fişleri | AcilisFisListesi / StokAcilisKayit | AppStockOpenings | ⚠️ B9 |
| Stok İşlemleri › Şubeler Arası Transfer | TransferFisListesi / FaturaTransferKayit | AppStockTransfers | ⚠️ B6 |
| Stok İşlemleri › Çıkış Fişleri | CikisFisListesi / StokCikisKayit | AppStockIssues | ⚠️ B9 |
| Stok İşlemleri › Üretim1 Fişleri (gizli menü) | Uretim1Liste / Uretim1Kayit | — | Eskide de kapalı (Visible=False), gerek yok |
| Stok İşlemleri › Üretim | Uretim2Liste / Uretim2Kayit | AppProductionVouchers | ⚠️ B4 |
| Stok İşlemleri › Sayım İşlemleri | StokSayimListe / StokSayimKayit | AppStockCounts | ⚠️ B7 |
| Stok İşlemleri › **Yönetim Gideri Stok Dağıtımı** | yongiddagstok | — | ❌ B5 |
| Stok İşlemleri › **Stokları Birleştir** | StokBirlestir | AppStockMerges | ❌ B3 (ekran var, işlem yok) |
| Stok İşlemleri › Transfer Farklı Ürün | TransferSubeUrun / TransferSubeUrunKayıt | AppProductTransfers | ⚠️ B6 |
| Muhasebe › Hesap Planı (+Hesap Detay) | HesapPlani, HesapDetay | AppAccountPlans (+Extre) | ⚠️ B10 |
| Muhasebe › Faturalar › Alış / Satış | AlisFaturaListesi, SatisFaturaListesi / FaturaAlisKayit, FaturaSatisKayit | AppPurchaseInvoices (+İade), AppSalesInvoices (+İade) | ⚠️ B8 |
| Muhasebe › Faturalar › Gümrük Nakliye | MuhasebeFaturaListesi / MuhFaturaAlisKayit | AppCustomsFreightInvoices | ✅ (eski bağlantı yöntemi de destekleniyor) |
| Muhasebe İşlemleri › Tediye / Tahsilat / Mahsup | MuhTediye*, MuhTahsilat*, MuhMahsup* | AppPaymentVouchers, AppReceiptVouchers, AppJournalVouchers | ✅ |
| Raporlar › Stok › Stok Hareketleri | RaporStokHareketleri.fr3 | AppStockMovementReports | ✅ (fr3 ile karşılaştırılmadı) |
| Raporlar › Stok › **Dönem Sonu Raporu Birim** | DonemSonuStokBirim.fr3 | — | ❌ C |
| Raporlar › Stok › **Dönem Sonu Raporu Birim Eksiler** | DonemSonuStokBirimEksiler.fr3 | — | ❌ C |
| Raporlar › Stok › Dönem Sonu Birim Üretim Maliyet | DonemSonuStokUretim.fr3 | AppProductionCostReports | ⚠️ C (mantık farklı olabilir) |
| Raporlar › Stok › **Dönem Sonu Birim Üretim Maliyet Tümü** | DonemSonuStokUretimTüm.fr3 | — | ❌ C |
| Raporlar › Cari › Cari Extre | CariEkstre.fr3 | AppAccountStatementReports | ✅ (1. aşamada tamamlandı; Rapor Türü bekliyor) |
| Raporlar › Muhasebe › **Mahsup / Tahsilat / Tediye Fişleri** | Muhasebe*.fr3 | — | ❌ C |
| Raporlar › Muhasebe › **Alış / Satış / Gümrük Nakliye Faturaları** | *Faturalari.fr3 | — | ❌ C |
| Raporlar › Mizan | Mizan.fr3 | AppTrialBalanceReports | ✅ (fr3 ile karşılaştırılmadı) |
| Raporlar › Dönem Sonu › Stok Durum | (menüde OnClick yok) | AppStockStatusReports | ✅ yenide fazladan |

Yalnızca yenide olanlar: Alış İade / Satış İade ayrı ekranları, Kur Değerlemesi, Dönem Devri, Üretim Randıman, Tevkifat Tanımları, Şirket Tanımları.

---

## B. Mantık farkları ve eksikler (formlardan çıkarılanlar)

### B1. Stok Kartı
- Eski alanlar: Kod, Ad, Grup, **Ek Bilgi**, Birim, Alış/Satış KDV, Barkod, **Tür**, **Ağırlık (StokUretimA)**, **Birleştirme Kodu (StokBirKodu)**.
- Yeni karşılıklar: Tür → `StockType` (eskide sabit liste: *Hammadde, Mamul, Ticari Mallar, Ürün*; yenide serbest metin), Ağırlık → `ProductionWeight`, Birleştirme Kodu → `MergeStockId`.
- **Eksik:** Stok Ek Bilgi alanı yok (bkz. B2).
- Eskide stok silinmeden önce stok fişi veya fatura satırında kullanılıp kullanılmadığı kontrol ediliyor. Yenide aynı kontrolün olup olmadığı doğrulanmalı.

### B2. Stok Ek Bilgiler — ekran yok
- Eski: `STOKEKBILGI (StokEkID, StokEkBilgi)` basit tanım tablosu; stok kartında açılır liste.
- **Kritik kullanım:** Stokları Birleştir, birleştirilecek stokları `StokEkBilgi = seçilen şubenin adı` koşuluyla buluyor.
  Yani Ek Bilgi fiilen "stok hangi şubede birleştirilir" bilgisi.
- ✅ **Yapıldı:** `App_StockExtraInfo` tanım ekranı + stok kartında Ek Bilgi (tanıma bağlantı, ad değişse de kayıt bozulmaz).
- **Karar:** Birleştirmede eski "Ek Bilgi = şube adı" kısıtı **uygulanmayacak** (ada bağlı eşleştirme; ad değişirse işlem değişir).

### B3. Stokları Birleştir — işlem yapılmıyor
- **Yeni:** Yalnızca "dönem tarihi + şube" kaydı tutuyor; **hiçbir stok hareketi üretmiyor**.
- **Eski (`StkBirlestirClick`):**
  1. Aynı şube + tarih için önceki "Stok Birleştirme" fişi varsa onayla iptal (Durum='S').
  2. Yeni `STOKFIS` (Islem='Stok Birleştirme', giren şube = seçilen şube).
  3. Birleştirme kodu dolu **ve** Ek Bilgisi = şube adı olan her stok için, seçilen tarihe kadar (Nakliye hareketleri hariç) şubedeki toplam miktar ve tutar alınır:
     - kaynak stok: **−miktar**, birim fiyat = ortalama maliyet (tutar/miktar)
     - hedef stok (StokBirKodu = hedefin StokKodu): **+miktar**, aynı ortalama maliyet
  4. Sonuç: kaynak stokların bakiyesi sıfırlanır, miktar ve maliyet hedef stoğa geçer.
- Eski hatalar: onaya "Hayır" denince yine ekleme yapılıyor; fiş Id'si `Top 1` ile alınıyor.
- ✅ **Yapıldı:** `App_StockMergeLine` satırları; kaynakta "Birleştirme Çıkış", hedefte "Birleştirme Giriş" hareketi.
  Aktarılan miktar/maliyet kayıt anında satırlara yazılır; tanım/ad değişiklikleri kayıtlı birleştirmeyi değiştirmez.
  Yalnızca kullanıcı "Yeniden Hesapla" derse güncellenir.

### B4. Üretim Fişi — otomatik satır oluşturma farklı
| | Eski (Uretim2Kayit.SatirEkleme) | Yeni (GenerateLines) |
|---|---|---|
| Kapsam | Seçilen **tarihe kadar** (`BlgcVW_STOKURETIM`) | Son üretimden bu yana, tarih sınırı yok |
| Hammadde miktarı | `Miktar / (UretimOran/1000) × 100 × (1 + Fire%)`; stok ağırlığı ≠ 1 ise `Miktar × StokUretimA / 1000` | `Mamul miktarı × ProductionQuantity` |
| Fire | Ekrandan girilen **Üretim Fire Oranı** uygulanıyor | Uygulanmıyor (0) |
| Ağırlık | `StokUretimA` kullanılıyor | `ProductionWeight` kullanılmıyor |
| Birim maliyet | Hammaddenin **son yürüyen ortalama maliyeti** (`MNetMaliyet`) | Son üretimden beri alış + satış iadelerinin ağırlıklı ortalaması |
- `BlgcVW_STOKURETIM` view'ı gelmeden "Miktar"ın neyi temsil ettiği (satış mı, satış−iade mi) kesinleşmez.
- ✅ **Yapıldı (karar):** tarih sınırı (Üretim Tarihi'ne kadar, son üretimden sonrası), fire oranı (ekrandan, hammadde × (1+fire%)),
  ağırlık (mamülün Üretim Ağırlığı 0/1 dışındaysa hammadde = miktar × ağırlık / 1000), maliyet = hammaddenin şubedeki
  Üretim Tarihi itibarıyla son yürüyen ortalaması. Eskiden farklı olarak fire ağırlıklı hesapta da uygulanıyor.
- ✅ Karar: ağırlıksız hesapta eski formül kullanılıyor: `Miktar / (Üretim Miktar/1000) × 100` (eski tanım değerleri aynen aktarılabilir).

### B5. Yönetim Gideri Stok Dağıtımı — ekran yok
- Mantık: o gün + şubedeki `730.%` borç toplamı ÷ o günün üretimindeki Σ(NetAdet × StokUretimA) = birim yönetim maliyeti;
  her üretim satırı için miktarı 0, NetMaliyet = birim maliyet olan "Uretim Maliyet" fişi.
- View hatası: payda alt sorgusu korelasyonsuz (tüm üretimleri topluyor ya da "more than 1 value" hatası veriyor).
- Yenide **çift sayım riski**: AppProductionCostReports zaten 720/730'u dağıtıyor. Karar gerekli.
- ✅ **Karar: stoğa yazılsın — yapıldı** (`AppOverheadDistributions`, menü: Stok İşlemleri › Yönetim Gideri Stok Dağıtımı, şema sürüm 45).
  - Şube + **tarih aralığı** + gider hesap kodları (varsayılan 730). Gider = o şubenin aralıktaki **borç** toplamı (fişler + faturalar).
  - Anahtar: üretim satırı KG = hammadde miktarı × hammaddenin Üretim Ağırlığı (yoksa 1); kuruş farkı en büyük satıra.
  - Her pay, mamüle üretim tarihinde miktarsız **"Yönetim Gideri Payı"** hareketi yazar (yürüyen ortalamaya girer).
  - Eski hatalar giderildi: payda yalnızca seçilen şube/aralık; aynı şube+aralık+hesap için ikinci dağıtım engelli; silme/geri yükleme/yeniden hesapla var.
  - Üretim Maliyet raporu: dağıtılmış hareketleri kendi gider dağıtımına **katmıyor**, stoğa yazılan payı ayrı sütunda gösteriyor (çift sayım yok).
  - Veri aktarımı notu: eskideki `Islem = 'Uretim Maliyet'` fişleri aktarılmamalı; aynı dönem yenide bu ekranla yeniden dağıtılmalı.

### B6. Şubeler Arası Transfer / Farklı Ürün Transfer
- Eski: stok seçilince birim fiyat, **çıkan şubedeki son yürüyen ortalama maliyetle** otomatik dolduruluyor.
- Yeni: birim fiyat elle giriliyor; otomatik maliyet önerisi yok. Yanlış fiyat girilirse giren şubenin maliyeti bozulur.
- ✅ **Yapıldı:** Stok seçilince birim fiyat, çıkan şubenin **fiş tarihi** itibarıyla yürüyen ortalama maliyetiyle dolar (eskide tarih bakılmadan son hareket); şube/tarih değişince yenilenir; 0 bırakılırsa kayıtta yazılır; bakiye aşımı uyarısı.
- ⚠️ **Yeni bulgu:** Farklı Ürün Transfer (`App_ProductTransfer`) fişleri **stok hareketi üretmiyor** (StockMovementService okumuyor).

### B7. Sayım
- Eski "Stokları Getir": **Hammadde dışındaki** stokları getiriyor (`StokTuru <> 'Hammadde'`); kayıtlı sayımda yalnızca eksik stokları ekliyor.
- Yeni: tüm aktif stokları getiriyor. Fark fişleri (Sayım Eksiği/Fazlası) yenide otomatik — eskide yoktu (yenisi daha gelişmiş).

### B8. Faturalar (Alış / Satış)
- **İskonto yok:** Eskide satır bazında İndirim Oranı ve fatura altında İndirim Toplamı var (`Ind1`, `Ind2`, `IndTutar`). Yenide hiç yok.
- **Döviz satır bazında:** Eskide her satırın kendi döviz kodu/kuru var (TL, USD, EURO, GBP). Yenide fatura başlığında tek döviz.
- **Satır birimi:** Eskide satırda Stok Birim var. Yenide satırda birim yok.
- **Özel Kod:** Eskide faturada `OzelKod1` var. Yenide yok.
- Tevkifat: eskide satırda "Kdv İnd. Oranı" (%), yenide Tevkifat Tanımı seçimi — eşdeğer.
- Gruplama: Eski Alış ekranı = Alış + **Satış İade**, Satış ekranı = Satış + **Alış İade**. Yenide iadeler ayrı ekran (veri aktarımında dikkat).
- Cari listesi: eskide `Tip IN (Alıcılar, Satıcılar)`; yenide `AccountType = Cari` olan detay hesaplar.
- ✅ **İskonto yapıldı:** satırda İndirim % (birim fiyata uygulanır, KDV/tevkifat indirimli net üzerinden), fatura altında Brüt Tutar + İndirim (döviz/TL). Alış, Alış İade, Satış, Satış İade. Şema sürüm 41.
- ✅ **Satır birimi yapıldı:** fatura satırında Birim (varsayılan stok kartı birimi, değiştirilebilir; bilgi amaçlı, dönüşüm yok). Eski satırlar stok birimiyle dolduruldu. Şema sürüm 43.
- ✅ **Özel Kod yapıldı:** Alış/Alış İade/Satış/Satış İade başlığında Özel Kod (50 karakter), listelerde sütun + filtre. Şema sürüm 44.
- Not: Faturada iki tarih var — stok hareketleri/maliyet/üretim **İşlem Tarihi**, cari hareketler/ekstre/mizan **Fatura Tarihi** kullanır; bu ayrım korunuyor.
- ✅ **Karar (döviz):** Fatura başına **tek döviz** kalacak (eskideki satır bazında döviz/kur alınmayacak).
  Veri aktarımında: tüm satırları aynı dövizde olan eski faturalar o dövizle; satırlarında farklı döviz
  olanlar TL fatura olarak aktarılacak (her satırın TL tutarı eski kendi kuruyla hesaplandığı için tutar değişmez).

### B9. İşlem türü listeleri (veri aktarımında eşleme gerekecek)
| Fiş | Eski | Yeni |
|---|---|---|
| Açılış | Açılış, **Üretim Fazlası** | İlk Giriş, Devir Girişi, Sayım Fazlası, Diğer |
| Çıkış | **Zayii**, **Tüketim** | Sarf Çıkışı, Fire, Sayım Eksiği, Diğer |
- "Üretim Fazlası" yenide yok. Zayii → Fire, Tüketim → Sarf Çıkışı varsayılabilir.

### B10. Hesap Planı
- Eski hesap tipleri: Alıcılar, Banka, Gelir, Genel, Gider, Kasa, Satıcılar (+ fişlerde Çek). Yenide AccountType karşılıkları kontrol edilmeli.
- Eski Hesap Detay ekranı: hesabın **şube bazında** borç / alacak / bakiye özeti. Yeni Extre'de şube kolonu var, şube bazında özet tablo yok.
- Eskide "Üç Hesap" (detay hesap) işareti kod uzunluğu/alt hesap varlığına göre toplu yeniden hesaplanıyor; yenide `IsDetail` kayıt sırasında güncelleniyor (eşdeğer).

### B11. Genel (tüm eski fiş ekranları)
- Liste ekranlarında **İncele** (salt okunur) var — kullanıcı istemediği için kapsam dışı (2. aşama iptal).
- Kullanıcı yetkileri: form bazında Listele/Kaydet/Düzelt/Sil — yenide ekran+işlem bazlı yetki var (eşdeğer).
- Eski kodda tekrarlayan hatalar: kayıt Id'si `Select Top 1 ... Order By Id Desc` ile alınıyor; kayıtlar ad ile (StokAdi, SubeAdi, Aciklama+Kodu) eşleniyor — aynı ada sahip iki kayıt yanlış eşlenir. Yenide Id ile çalışıldığından bu sorunlar yok.

---

## C. Raporlar (Fr3 dosyalarından)

> Raporların veri kaynağı `BlgcVW_STOKDETAY`, `BlgcVW_STOKDETAYSP`, `BlgcVW_HESAPDETAY`, `VW_*` view'ları.
> Bunların tanımı hâlâ yok (`SQL Script.txt` boş); aşağıdaki mantık rapor sorgularından çıkarıldı.

### C1. Cari Ekstre (CariEkstre.fr3)
- Filtreler: Başlangıç/Bitiş Tarihi, Şube Adı, Cari Adı, Cari Başlangıç/Bitiş (hesap **kodu** aralığı), **Rapor Türü**.
- **Rapor Türü = `Cari Ekstre Detay` / `Cari Ekstre Özet`**
  - Detay: hareketler, **şube bazında gruplu** ("… ŞUBESİ TOPLAMI": Borç, Alacak, Bakiye, Döviz Bakiye) + genel toplam.
  - Özet: hareket yok; **şube + hesap + döviz** başına tek satır: Borç, Alacak, Bakiye, D.Borç, D.Alacak, D.Bakiye; şube ara toplamı + genel toplam.
- Eski raporda **devir yok** (yalnızca tarih aralığındaki hareketler). Yenide devir + yürüyen bakiye var (yenisi daha doğru).
- Yeni durum: 1. aşamada filtreler yapıldı. **Eksik: Özet türü ve şube bazında ara toplamlar.**
- ✅ **Yapıldı:** Rapor Türü (Detay / Özet). Özet: şube + hesap + döviz başına dönem Borç/Alacak/Bakiye ve döviz karşılıkları, "… ŞUBESİ TOPLAMI" ve genel toplam; CSV dışa aktarımı da Özet'i destekler. Detay'a "Şube Toplamları" kartı eklendi. Devir + yürüyen bakiye yenideki gibi korundu.

### C2. Stok Hareketleri (RaporStokHareketleri.fr3)
- Filtreler: Tarih, Şube, Stok Adı, Stok Grup, Rapor Türü: **Alış Detay / Alış Özet / Satış Detay / Satış Özet / Tümü Detay / Tümü Özet**.
- Özet = şube + stok + birim başına toplam Adet, Tutar, Net Tutar, Net Toplam.
- Yeni: Tarih, Şube, Stok Grubu, Stok, İşlem Türü filtreleri var; stok/şube gruplu. **Eksik: yalnızca özet görünüm.**
- ✅ **Yapıldı:** Görünüm = Detay / Özet. Özet: şube + stok + birim başına hareket sayısı, giriş, çıkış, net miktar, net tutar; şube ve genel toplam. Alış/Satış ayrımı mevcut İşlem Türü filtresiyle yapılır.

### C3. Dönem Sonu Raporu Birim (DonemSonuStokBirim.Fr3) — yenide yok
- Kapsam: yalnızca **StokTuru = 'Mamul'** stoklar. Filtreler: Başlangıç/Bitiş Tarihi, Şube, Stok Grup.
- Şube + stok başına, hem **Adet** hem **KG** (= Adet × StokUretimA / yeni: `ProductionWeight`):
  | Kolon | Hesap |
  |---|---|
  | Önceki Zaman Devir | başlangıç tarihine kadarki tüm hareketler |
  | Aktif Zaman Üretim | dönemdeki "Üretim" hareketleri |
  | Aktif Zaman Satış | dönemdeki "Satış%" hareketleri (Satış İade dahil) |
  | Aktif Zaman Transfer | dönemdeki "Şube Transfer%" hareketleri |
  | Aktif Zaman Bakiye | Devir + Üretim + Satış + Transfer |
- **Eski hata:** Devir `Tarih <= Başlangıç`, dönem `Tarih BETWEEN Başlangıç…` → başlangıç günündeki hareketler **iki kez** sayılıyor. Yenide devir `< Başlangıç` olmalı.
- Not: Bakiye yalnızca bu 4 türden oluşuyor; açılış/çıkış/sayım fişleri bakiyeye girmiyor (devir hariç). Bilerek mi yapılmış — karar gerekli.
- ✅ **Yapıldı (karar: eskisi gibi):** `AppPeriodEndUnitReports`. Bakiye = Devir + Üretim + Satış (+iade) + Transfer; diğer fişler yalnızca devre girer. Devir `< Başlangıç` (çift sayım düzeltildi). Stok Türü filtresi (varsayılan Mamul; "Mamül" yazımı da eşleşir). KG = Adet × Üretim Ağırlığı (yoksa 1). Şube toplamı + genel toplam, yazdırılabilir.

### C4. Dönem Sonu Raporu Birim Eksiler (DonemSonuStokBirimEksiler.Fr3) — yenide yok
- C3 ile birebir aynı; yalnızca **Bakiye KG < 0** olan satırlar.
- ✅ **Yapıldı:** aynı ekran, "Yalnızca eksiler" seçeneği (menüde ayrı bağlantı).

### C5. Dönem Sonu Birim Üretim Maliyet (DonemSonuStokUretim.Fr3) — yenide **farklı mantıkla** var
- Filtreler: Başlangıç/Bitiş Tarihi, Şube (zorunlu).
- Gider kaynakları: Hesap Planı'nda **Özel Kod1 = `Maliyet1`…`Maliyet5`** olan hesapların dönemdeki, **o şubenin** fişlerindeki **borç** toplamı:
  `Maliyet1 = İşçilik`, `Maliyet2 = Enerji`, `Maliyet3 = Su`, `Maliyet4 = Genel Üretim`, `Maliyet5 = Amortisman`.
- Dağıtım anahtarı: üretim satırının **KG**'si (NetAdet × hammaddenin StokUretimA) / şubenin dönemdeki toplam üretim KG'si.
- Her üretim satırı için 5 gider kolonu + Toplam.
- **Yeni rapordan farkları:** yenide giderler hesap kodu önekiyle (720, 730) seçiliyor, **şube ayrımı yok**, anahtar hammadde değeri / üretilen miktar, kolonlar gider türüne göre ayrılmıyor.
- ✅ **Yapıldı (karar: eskisi gibi Özel Kod):** rapor eski mantığa çevrildi. Şube zorunlu; giderler Hesap Planı Özel Kod = Maliyet1..5 olan hesapların o şubedeki dönem borç toplamı; anahtar üretim satırı KG'si (hammadde miktarı × hammaddenin Üretim Ağırlığı, yoksa 1); satır başına 5 gider kolonu + Toplam, kuruş farkı en büyük satıra. Yönetim Gideri Stok Dağıtımı ile mamüle zaten yazılmış hareketler (aynı şube/tarih/hesap öneki) tekrar dağıtılmaz, ayrıca gösterilir.

### C6. Dönem Sonu Birim Üretim Maliyet Tümü (DonemSonuStokUretimTüm.Fr3) — yenide yok
- Aynı filtreler. Kolonlar:
  - **Yönetim Giderleri** = Özel Kod1 `Maliyet%` olan tüm hesapların borç toplamı × satırın KG payı
  - **Üretim Giderleri** = o stoğun dönemdeki üretim satırlarında Σ(NetAdet × NetMaliyet) (hammadde maliyeti)
  - **Toplam**
- **Eski hata:** satırlar üretim satırı bazında, "Üretim Giderleri" ise stok bazında toplam → aynı stoğun birden fazla üretim satırı varsa hammadde maliyeti **tekrar tekrar** yazılıyor.
- ✅ **Yapıldı:** aynı ekranda Rapor Türü = Tümü. Yönetim Giderleri (5 gider toplamı) + varsa Stoğa Yazılan Yönetim Gideri + Üretim Giderleri (satırın **kendi** hammadde maliyeti; eski hata düzeltildi) + Toplam + Birim Maliyet.

### C7. Mizan (Mizan.fr3)
- Filtreler: Tarih, Şube, **Hesap Kodu Aralığı**, Rapor Türü **Muavin / Mizan**.
- Yeni: Tarih, Seviye, Hesap Kodu (önek), Hareketsizleri göster. **Eksik: Şube filtresi, kod aralığı.** Muavin karşılığı Cari Extre'de var.
- ✅ **Yapıldı:** Şube filtresi (devir dahil yalnızca o şubenin hareketleri) ve Hesap Kodu Başlangıç/Bitiş (dahil; bitiş kodunun alt hesapları da kapsanır). Ekstre bağlantısı şubeyi taşır. Yeni küsurat/şema gerekmedi.

### C8. Liste raporları (filtresiz, tüm kayıtlar, şube gruplu)
| Rapor | Kolonlar | Not |
|---|---|---|
| Alış Faturaları | Tarih, Şube, Ünvan, Hesap Kodu, Fatura No, Matrah, Net KDV, Genel Tutar | Yalnızca 'Alış' (Satış İade hariç) |
| Satış Faturaları | aynı | Yalnızca 'Satış' |
| Gümrük Nakliye Faturaları | Tarih, Şube, Ünvan, Hesap Kodu, Fatura No, Matrah, KDV, Genel Tutar | **Eski hata:** `Satış Or Alış And Durum='A'` parantezsiz → iptal edilmiş Satış kayıtları da geliyor |
| Mahsup / Tahsilat / Tediye Fişleri | Fiş No, Tarih, Şube, Cari, Borç, Alacak | — |
- Yenide bu 6 rapor yok. Liste ekranları benzer veriyi gösteriyor ama şube gruplu, toplamlı, yazdırılabilir rapor yok.
- ✅ **Yapıldı:** `AppListReports` (tek ekran, menüde 6 bağlantı). Tarih (varsayılan yıl başı–bugün) ve şube filtresi; şube gruplu, ara toplamlı, genel toplamlı, yazdırılabilir. Faturalar TL tutarlarla, Fatura Tarihi'ne göre; iadeler hariç. Gümrük Nakliye'de yalnızca aktif kayıtlar (eski hata düzeltildi). Fişler satır bazında (Fiş No, Tarih, Hesap, Açıklama, Borç, Alacak).

### C9. Belge çıktıları (yazdırma)
- Eskide fatura (alış/satış/muhasebe), açılış/çıkış/transfer/sayım fişi, tahsilat/tediye/mahsup fişi için yazdırma şablonları var.
- Yenide belge yazdırma yok.
- ✅ **Yapıldı (karar: sade A4):** `AppDocumentPrints` ortak şablon; alış, alış iade, satış, satış iade, gümrük nakliye faturaları, açılış/çıkış/transfer/sayım fişleri, mahsup/tahsilat/tediye fişleri. Düzenleme ekranlarında "Yazdır" butonu (yeni sekme, tarayıcıdan yazdır / PDF). Yetki belgenin kendi ekranının görüntüleme hakkından gelir. İptal edilmiş belgede "İPTAL" damgası.

## D. Önerilen çalışma sırası
1. **B3 Stokları Birleştir** — ekran var ama stok etkisi yok; veriyi doğrudan bozar. (B2 kararıyla birlikte)
2. **B8 Fatura iskontosu** (+ satır birimi, özel kod; satır dövizi için karar)
3. **B6 Transferde otomatik maliyet önerisi**
4. **B4 Üretim satır oluşturma** farkları (fire, ağırlık, tarih sınırı, maliyet) — `BlgcVW_STOKURETIM` ile kesinleşir
5. **B5 Yönetim Gideri Dağıtımı** — çift sayım kararıyla
6. **C Raporlar** — C3/C4 Dönem Sonu Birim (+Eksiler), C1 Cari Ekstre Özet, C5/C6 Üretim Maliyet (karar), C8 liste raporları, C2/C7 küçük farklar
7. B7, B9, B10 küçük farklar
