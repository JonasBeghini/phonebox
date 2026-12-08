// The Windows setup card and the layout catalog share the webcam name in each locale.
(() => {
  const labels = {
    en: ['Phone webcam', 'Allow the connected phone to start its webcam', 'Lens', 'Rear', 'Front', 'Video mode', 'Connect an Android 12 or newer phone over USB. Add Phone webcam to its panel and allow control. In OBS, capture the PhoneBox Webcam window and select that source for OBS Virtual Camera.', 'Use this Android phone as a webcam on Windows over USB.', 'Allow webcam control from the phone'],
    tr: ['Telefon web kamerası', 'Bağlı telefonun web kamerasını başlatmasına izin ver', 'Lens', 'Arka', 'Ön', 'Video modu', 'Android 12 veya üstü bir telefonu USB ile bağlayın. Panele Telefon web kamerasını ekleyin ve denetime izin verin. OBS’de PhoneBox Webcam penceresini yakalayıp sanal kamera kaynağı olarak seçin.', 'Bu Android telefonu USB üzerinden Windows web kamerası olarak kullanın.', 'Telefondan web kamerası denetimine izin ver'],
    de: ['Handy-Webcam', 'Dem verbundenen Handy erlauben, die Webcam zu starten', 'Objektiv', 'Rückseite', 'Vorderseite', 'Videomodus', 'Verbinde ein Handy mit Android 12 oder neuer per USB. Füge die Handy-Webcam zum Panel hinzu und erlaube die Steuerung. Erfasse in OBS das Fenster PhoneBox Webcam und wähle es als Quelle für die virtuelle Kamera.', 'Dieses Android-Handy über USB als Webcam für Windows nutzen.', 'Webcam-Steuerung vom Handy erlauben'],
    fr: ['Webcam du téléphone', 'Autoriser le téléphone connecté à démarrer sa webcam', 'Objectif', 'Arrière', 'Avant', 'Mode vidéo', 'Connectez un téléphone sous Android 12 ou version ultérieure par USB. Ajoutez sa webcam au panneau et autorisez la commande. Dans OBS, capturez la fenêtre PhoneBox Webcam et sélectionnez-la comme source de la caméra virtuelle.', 'Utilisez ce téléphone Android comme webcam sous Windows via USB.', 'Autoriser la commande de la webcam depuis le téléphone'],
    es: ['Cámara web del teléfono', 'Permitir que el teléfono conectado inicie su cámara web', 'Lente', 'Trasera', 'Frontal', 'Modo de vídeo', 'Conecta por USB un teléfono con Android 12 o posterior. Añade su cámara web al panel y permite el control. En OBS, captura la ventana PhoneBox Webcam y elígela como fuente de la cámara virtual.', 'Usa este teléfono Android como cámara web de Windows por USB.', 'Permitir el control de la cámara web desde el teléfono'],
    it: ['Webcam del telefono', 'Consenti al telefono collegato di avviare la webcam', 'Obiettivo', 'Posteriore', 'Anteriore', 'Modalità video', 'Collega via USB un telefono con Android 12 o successivo. Aggiungi la webcam al pannello e abilita il controllo. In OBS, cattura la finestra PhoneBox Webcam e selezionala come sorgente della fotocamera virtuale.', 'Usa questo telefono Android come webcam su Windows via USB.', 'Consenti il controllo della webcam dal telefono'],
    pt: ['Webcam do telemóvel', 'Permitir que o telemóvel ligado inicie a webcam', 'Objetiva', 'Traseira', 'Frontal', 'Modo de vídeo', 'Ligue por USB um telemóvel com Android 12 ou posterior. Adicione a webcam ao painel e permita o controlo. No OBS, capture a janela PhoneBox Webcam e selecione-a como fonte da câmara virtual.', 'Utilize este telemóvel Android como webcam no Windows por USB.', 'Permitir o controlo da webcam a partir do telemóvel'],
    'pt-BR': ['Webcam do telefone', 'Permitir que o telefone conectado inicie a webcam', 'Lente', 'Traseira', 'Frontal', 'Modo de vídeo', 'Conecte por USB um telefone com Android 12 ou superior. Adicione a webcam ao painel e permita o controle. No OBS, capture a janela PhoneBox Webcam e selecione essa fonte para a câmera virtual.', 'Use este telefone Android como webcam no Windows por USB.', 'Permitir o controle da webcam pelo telefone'],
    nl: ['Telefoonwebcam', 'De verbonden telefoon toestaan de webcam te starten', 'Lens', 'Achter', 'Voor', 'Videomodus', 'Sluit een telefoon met Android 12 of nieuwer aan via USB. Voeg de webcam aan het paneel toe en sta bediening toe. Leg in OBS het venster PhoneBox Webcam vast en kies dit als bron voor de virtuele camera.', 'Gebruik deze Android-telefoon als webcam voor Windows via USB.', 'Webcambediening vanaf de telefoon toestaan'],
    pl: ['Kamera telefonu', 'Zezwól połączonemu telefonowi na uruchomienie kamery', 'Obiektyw', 'Tylny', 'Przedni', 'Tryb wideo', 'Podłącz przez USB telefon z Androidem 12 lub nowszym. Dodaj kamerę do panelu i zezwól na sterowanie. W OBS przechwyć okno PhoneBox Webcam i wybierz je jako źródło kamery wirtualnej.', 'Użyj tego telefonu z Androidem jako kamery w Windows przez USB.', 'Zezwól na sterowanie kamerą z telefonu'],
    ru: ['Камера телефона', 'Разрешить подключённому телефону включать камеру', 'Объектив', 'Задний', 'Передний', 'Режим видео', 'Подключите по USB телефон с Android 12 или новее. Добавьте камеру на панель и разрешите управление. В OBS захватите окно PhoneBox Webcam и выберите его источником виртуальной камеры.', 'Используйте этот Android-телефон как веб-камеру Windows по USB.', 'Разрешить управление камерой с телефона'],
    el: ['Κάμερα τηλεφώνου', 'Να επιτρέπεται στο συνδεδεμένο τηλέφωνο να ενεργοποιεί την κάμερα', 'Φακός', 'Πίσω', 'Μπροστά', 'Λειτουργία βίντεο', 'Συνδέστε με USB ένα τηλέφωνο με Android 12 ή νεότερο. Προσθέστε την κάμερα στον πίνακα και επιτρέψτε τον έλεγχο. Στο OBS καταγράψτε το παράθυρο PhoneBox Webcam και επιλέξτε το ως πηγή της εικονικής κάμερας.', 'Χρησιμοποιήστε αυτό το τηλέφωνο Android ως κάμερα στα Windows μέσω USB.', 'Να επιτρέπεται ο έλεγχος της κάμερας από το τηλέφωνο'],
    vi: ['Webcam điện thoại', 'Cho phép điện thoại đã kết nối bật webcam', 'Ống kính', 'Sau', 'Trước', 'Chế độ video', 'Kết nối điện thoại chạy Android 12 trở lên qua USB. Thêm webcam vào bảng điều khiển và cho phép điều khiển. Trong OBS, chọn cửa sổ PhoneBox Webcam làm nguồn cho máy ảnh ảo.', 'Dùng điện thoại Android này làm webcam trên Windows qua USB.', 'Cho phép điều khiển webcam từ điện thoại'],
    ro: ['Camera web a telefonului', 'Permite telefonului conectat să pornească această cameră', 'Obiectiv', 'Spate', 'Față', 'Mod video', 'Conectează prin USB un telefon cu Android 12 sau mai nou. Adaugă camera în panou și permite controlul. În OBS, capturează fereastra PhoneBox Webcam și alege-o ca sursă pentru camera virtuală.', 'Folosește acest telefon Android drept cameră web în Windows prin USB.', 'Permite controlul camerei de pe telefon'],
    zh: ['手机摄像头', '允许已连接的手机启动摄像头', '镜头', '后置', '前置', '视频模式', '通过 USB 连接 Android 12 或更高版本的手机。将手机摄像头添加到面板并允许控制。在 OBS 中捕获 PhoneBox Webcam 窗口，并将其选为虚拟摄像头的来源。', '通过 USB 将此 Android 手机用作 Windows 摄像头。', '允许从手机控制摄像头'],
    ja: ['スマートフォンのウェブカメラ', '接続中のスマートフォンからカメラを起動できるようにする', 'レンズ', '背面', '前面', '映像モード', 'Android 12 以降のスマートフォンを USB で接続します。パネルにウェブカメラを追加し、操作を許可します。OBS で PhoneBox Webcam ウィンドウをキャプチャし、仮想カメラのソースに指定します。', 'この Android スマートフォンを USB 経由で Windows のウェブカメラとして使います。', 'スマートフォンからウェブカメラの操作を許可する'],
    ko: ['휴대폰 웹캠', '연결된 휴대폰에서 웹캠을 시작하도록 허용', '렌즈', '후면', '전면', '영상 모드', 'Android 12 이상 휴대폰을 USB로 연결하세요. 패널에 웹캠을 추가하고 제어를 허용하세요. OBS에서 PhoneBox Webcam 창을 캡처하고 가상 카메라의 소스로 선택하세요.', '이 Android 휴대폰을 USB로 연결하여 Windows 웹캠으로 사용합니다.', '휴대폰에서 웹캠 제어 허용'],
    id: ['Kamera web ponsel', 'Izinkan ponsel yang terhubung menyalakan kamera web', 'Lensa', 'Belakang', 'Depan', 'Mode video', 'Sambungkan ponsel Android 12 atau lebih baru melalui USB. Tambahkan kamera ke panel dan izinkan kontrol. Di OBS, tangkap jendela PhoneBox Webcam dan pilih sebagai sumber kamera virtual.', 'Gunakan ponsel Android ini sebagai kamera web Windows melalui USB.', 'Izinkan kontrol kamera web dari ponsel'],
    th: ['เว็บแคมจากโทรศัพท์', 'อนุญาตให้โทรศัพท์ที่เชื่อมต่อเปิดเว็บแคม', 'เลนส์', 'ด้านหลัง', 'ด้านหน้า', 'โหมดวิดีโอ', 'เชื่อมต่อโทรศัพท์ Android 12 ขึ้นไปผ่าน USB เพิ่มเว็บแคมในแผงควบคุมและอนุญาตให้ควบคุม ใน OBS ให้จับภาพหน้าต่าง PhoneBox Webcam แล้วเลือกเป็นแหล่งของกล้องเสมือน', 'ใช้โทรศัพท์ Android นี้เป็นเว็บแคมของ Windows ผ่าน USB', 'อนุญาตให้ควบคุมเว็บแคมจากโทรศัพท์'],
    uk: ['Камера телефона', 'Дозволити підключеному телефону вмикати камеру', 'Об’єктив', 'Задній', 'Передній', 'Режим відео', 'Підключіть через USB телефон з Android 12 або новішим. Додайте камеру на панель і дозвольте керування. В OBS захопіть вікно PhoneBox Webcam і виберіть його джерелом віртуальної камери.', 'Використовуйте цей телефон Android як вебкамеру Windows через USB.', 'Дозволити керування камерою з телефона'],
    hi: ['फ़ोन वेबकैम', 'कनेक्ट किए गए फ़ोन को वेबकैम शुरू करने दें', 'लेंस', 'पिछला', 'सामने का', 'वीडियो मोड', 'Android 12 या उसके बाद का फ़ोन USB से जोड़ें। पैनल पर वेबकैम जोड़ें और नियंत्रण की अनुमति दें। OBS में PhoneBox Webcam विंडो कैप्चर करें और उसे वर्चुअल कैमरे के स्रोत के रूप में चुनें।', 'इस Android फ़ोन को USB से Windows का वेबकैम बनाएं।', 'फ़ोन से वेबकैम नियंत्रित करने दें'],
    cs: ['Webkamera telefonu', 'Povolit připojenému telefonu spustit webkameru', 'Objektiv', 'Zadní', 'Přední', 'Režim videa', 'Připojte telefon s Androidem 12 nebo novějším přes USB. Přidejte webkameru na panel a povolte ovládání. V OBS zachyťte okno PhoneBox Webcam a zvolte je jako zdroj virtuální kamery.', 'Použijte tento telefon s Androidem jako webkameru ve Windows přes USB.', 'Povolit ovládání webkamery z telefonu'],
    ar: ['كاميرا ويب الهاتف', 'السماح للهاتف المتصل بتشغيل كاميرا الويب', 'العدسة', 'الخلفية', 'الأمامية', 'وضع الفيديو', 'صِل هاتفًا يعمل بنظام Android 12 أو أحدث عبر USB. أضف الكاميرا إلى اللوحة واسمح بالتحكم. في OBS التقط نافذة PhoneBox Webcam وحددها مصدرًا للكاميرا الافتراضية.', 'استخدم هاتف Android هذا كاميرا ويب في Windows عبر USB.', 'السماح بالتحكم في كاميرا الويب من الهاتف'],
    'zh-Hant': ['手機網路攝影機', '允許已連線的手機啟動攝影機', '鏡頭', '後置', '前置', '視訊模式', '透過 USB 連接 Android 12 或更新版本的手機。將攝影機新增到面板並允許控制。在 OBS 擷取 PhoneBox Webcam 視窗，並將它選為虛擬攝影機的來源。', '透過 USB 將這部 Android 手機當作 Windows 的網路攝影機。', '允許從手機控制攝影機'],
  };
  const actions = {
    tr: ['Web kamerasını başlat', 'Web kamerasını durdur', 'Telefon web kamerası durduruldu'],
    de: ['Webcam starten', 'Webcam stoppen', 'Handy-Webcam gestoppt'],
    fr: ['Démarrer la webcam', 'Arrêter la webcam', 'Webcam du téléphone arrêtée'],
    es: ['Iniciar cámara web', 'Detener cámara web', 'Cámara web del teléfono detenida'],
    it: ['Avvia webcam', 'Ferma webcam', 'Webcam del telefono arrestata'],
    pt: ['Iniciar webcam', 'Parar webcam', 'Webcam do telemóvel desligada'],
    'pt-BR': ['Iniciar webcam', 'Parar webcam', 'Webcam do telefone desligada'],
    nl: ['Webcam starten', 'Webcam stoppen', 'Telefoonwebcam gestopt'],
    pl: ['Uruchom kamerę', 'Zatrzymaj kamerę', 'Kamera telefonu zatrzymana'],
    ru: ['Включить камеру', 'Остановить камеру', 'Камера телефона остановлена'],
    el: ['Ενεργοποίηση κάμερας', 'Διακοπή κάμερας', 'Η κάμερα του τηλεφώνου σταμάτησε'],
    vi: ['Bật webcam', 'Tắt webcam', 'Đã tắt webcam điện thoại'],
    ro: ['Pornește camera web', 'Oprește camera web', 'Camera web a telefonului a fost oprită'],
    zh: ['启动摄像头', '停止摄像头', '手机摄像头已停止'],
    ja: ['ウェブカメラを開始', 'ウェブカメラを停止', 'スマートフォンのウェブカメラを停止しました'],
    ko: ['웹캠 시작', '웹캠 중지', '휴대폰 웹캠을 중지했습니다'],
    id: ['Mulai kamera web', 'Hentikan kamera web', 'Kamera web ponsel dihentikan'],
    th: ['เปิดเว็บแคม', 'ปิดเว็บแคม', 'ปิดเว็บแคมจากโทรศัพท์แล้ว'],
    uk: ['Увімкнути камеру', 'Зупинити камеру', 'Камеру телефона зупинено'],
    hi: ['वेबकैम शुरू करें', 'वेबकैम बंद करें', 'फ़ोन का वेबकैम बंद है'],
    cs: ['Spustit webkameru', 'Zastavit webkameru', 'Webkamera telefonu byla zastavena'],
    ar: ['تشغيل كاميرا الويب', 'إيقاف كاميرا الويب', 'توقفت كاميرا ويب الهاتف'],
    'zh-Hant': ['啟動網路攝影機', '停止網路攝影機', '手機網路攝影機已停止'],
  };
  const settings = ['title', 'enable', 'lens', 'back', 'front', 'mode', 'hint'];
  const packs = window.PhoneBoxLocaleData || {};
  for (const [locale, row] of Object.entries(labels)) {
    const old = packs[locale] || {};
    const strings = { ...old.strings };
    settings.forEach((key, index) => { strings['s.phoneWebcam.' + key] = row[index]; });
    packs[locale] = {
      ...old,
      strings,
      catalog: {
        ...old.catalog,
        'Phone webcam': row[0],
        'Use this Android phone as a webcam on Windows over USB.': row[7],
        'Allow webcam control from the phone': row[8],
      },
      ...(actions[locale] && { panel: {
        ...old.panel,
        'Phone webcam': row[0],
        'Start webcam': actions[locale][0],
        'Stop webcam': actions[locale][1],
        'Phone webcam stopped': actions[locale][2],
      } }),
    };
  }
  window.PhoneBoxLocaleData = packs;
})();
