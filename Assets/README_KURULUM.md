# AĞAÇ TIRMANICILARI – Unity 6 / NGO / Relay (1-4 oyuncu)

## Kurulum (5 adım)
1. Unity Hub'da **Unity 6 (3D, Built-in veya URP)** ile yeni boş proje aç.
2. Bu zip'teki **`Assets/TreeClimbers`** klasörünü projenin `Assets/` içine kopyala.
3. Unity açılınca gelen pencerelerde:
   - "Eksik paketler yüklenecek" → **Yükle** (Netcode for GameObjects, Multiplayer Services, Input System).
   - Paketler gelince "Sahne ve prefablar otomatik kurulsun mu?" → **Kur**.
   (Pencere çıkmazsa menüden: `TreeClimbers > 0 - Gerekli Paketleri Yükle`, sonra `TreeClimbers > 1 - Sahne ve Prefabları Kur`.)
4. Input ayarı değişirse Unity editörü yeniden başlatmak isteyecek → **Evet**.
5. `Assets/TreeClimbers/Scenes/Game.unity` açık olsun, **Play**.

## Relay (online) için
- Edit > Project Settings > Services: projeyi bir Unity Cloud projesine bağla.
- Unity Dashboard'da Relay'in açık olduğundan emin ol. Menüde "Oyun Kur (Relay)" → ekranda 6 haneli **oturum kodu** çıkar; arkadaşlar "Koda Katıl" ile girer.
- Relay'siz test: "Yerel Host" + ikinci pencerede (Multiplayer Play Mode / build) "IP'ye Katıl" 127.0.0.1.

## Kontroller (oyunda F1)
WASD, Mouse, Shift koş, Space zıpla · Ağaca yaklaş: **sol/sağ tık sırayla** tırman · Space/C tutunmayı bırak
E etkileşim (meyve topla basılı tut / kaldır / araba / sat / dükkan / makara) · G çantayı arabaya boşalt · Q meyve at · X ezik meyveleri at
F it · V (basılı) çek · R iple bağla/çöz · Z (basılı) ipi sar · 1 makara · 2 trambolin/ağ · 3 kalas · 4 içecek · Esc menü

## Oyun akışı
Meyve topla (çanta) → arabaya boşalt (G) → arabayı (E ile tut, ittir/çek) rampalı yoldan markete götür → satış alanında E ile sat → dükkanda yükseltme/eşya al.
Gün 7 dk (Cfg.DayLength); gün bitince özet ekranı, host "Sonraki Gün" der; meyveler yeniden rastgele dolar, hava değişir.
Hava: Güneşli (stamina yenilenmesi +%25) · Yağmurlu (kaygan, meyve +%25, Ay Meyvesi) · Rüzgarlı (savurur, +%40 meyve).
Zirve bayrağına (70 m) ulaşmak +2500$ bonus.

## Ayarlar (Scripts/Core.cs → Cfg, PlayerController sabitleri)
Gün süresi, ağaç boyu, meyve değerleri, upgrade/eşya fiyatları Cfg içinde. Tırmanma: PlayerController (StepLen, DoClimbClick maliyetleri), zorluk: ClimbSurface.Difficulty.

## Önemli not
Kod Unity içinde derlenip test EDİLEMEDİ (bu ortamda Unity yok). İlk açılışta paket sürümlerine bağlı küçük derleme uyarı/hataları çıkabilir; Console'daki satır numarasıyla çoğunlukla tek satırlık düzeltmedir.
Ragdoll kolları ters dönerse `PlayerRagdoll.ArmSign = -1` yap.
Mimari: oyuncu fiziği sahibi (owner) tarafında, araba/meyve fiziği host'ta simüle edilir; ip/it/çek gibi etkileşimler RPC ile.
