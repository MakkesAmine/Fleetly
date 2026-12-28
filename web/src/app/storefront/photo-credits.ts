/** Who took each photo, and the licence that allows us to show it. Every photo was cropped and its number plate blurred. */
export interface PhotoCredit {
  key: string;
  title: string;
  author: string;
  licence: string;
  licenceUrl: string;
  source: string;
}

export const PHOTO_CREDITS: PhotoCredit[] = [
  {
    key: 'byd-dolphin',
    title: 'BYD Dolphin IAA 2023 1X7A0367',
    author: 'Alexander-93',
    licence: 'CC BY-SA 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
    source: 'https://commons.wikimedia.org/wiki/File:BYD_Dolphin_IAA_2023_1X7A0367.jpg',
  },
  {
    key: 'dacia-duster',
    title: '2022 Dacia Duster Extreme SE TC2 4X2 Auto',
    author: 'Calreyn88',
    licence: 'CC BY-SA 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
    source: 'https://commons.wikimedia.org/wiki/File:2022_Dacia_Duster_Extreme_SE_TC2_4X2_Auto.jpg',
  },
  {
    key: 'dacia-sandero',
    title: '2021 Dacia Sandero Stepway Prestige TCE 1.0 Front (1)',
    author: 'Vauxford',
    licence: 'CC BY-SA 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
    source:
      'https://commons.wikimedia.org/wiki/File:2021_Dacia_Sandero_Stepway_Prestige_TCE_1.0_Front_(1).jpg',
  },
  {
    key: 'ford-kuga',
    title: '2020 Ford Kuga Titanium First Edition EcoBlue 1.5',
    author: 'Vauxford',
    licence: 'CC BY-SA 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
    source:
      'https://commons.wikimedia.org/wiki/File:2020_Ford_Kuga_Titanium_First_Edition_EcoBlue_1.5.jpg',
  },
  {
    key: 'ford-puma',
    title: '2020 Ford Puma Titanium EcoBoost Hybrid 1.0 Front',
    author: 'Vauxford',
    licence: 'CC BY-SA 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
    source:
      'https://commons.wikimedia.org/wiki/File:2020_Ford_Puma_Titanium_EcoBoost_Hybrid_1.0_Front.jpg',
  },
  {
    key: 'ford-tourneo',
    title: 'Ford Tourneo Custom (2023) Autofrühling Ulm IMG 9360',
    author: 'Alexander-93',
    licence: 'CC BY-SA 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
    source:
      'https://commons.wikimedia.org/wiki/File:Ford_Tourneo_Custom_(2023)_Autofr%C3%BChling_Ulm_IMG_9360.jpg',
  },
  {
    key: 'hyundai-creta',
    title: '2022 Hyundai Creta 1.6 Plus (Chile) front view',
    author: 'RL GNZLZ',
    licence: 'CC BY-SA 2.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/2.0',
    source:
      'https://commons.wikimedia.org/wiki/File:2022_Hyundai_Creta_1.6_Plus_(Chile)_front_view.jpg',
  },
  {
    key: 'hyundai-i10',
    title: 'Hyundai Grand i10 1.2 Design 2026 (cropped)',
    author: 'RL GNZLZ',
    licence: 'CC BY-SA 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
    source:
      'https://commons.wikimedia.org/wiki/File:Hyundai_Grand_i10_1.2_Design_2026_(cropped).jpg',
  },
  {
    key: 'hyundai-staria',
    title: '2023 Hyundai Staria Style S',
    author: 'Chanokchon',
    licence: 'CC BY-SA 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
    source: 'https://commons.wikimedia.org/wiki/File:2023_Hyundai_Staria_Style_S.jpg',
  },
  {
    key: 'hyundai-tucson',
    title: 'Hyundai Tucson (NX4) 1X7A0424',
    author: 'Alexander Migl',
    licence: 'CC BY-SA 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
    source: 'https://commons.wikimedia.org/wiki/File:Hyundai_Tucson_(NX4)_1X7A0424.jpg',
  },
  {
    key: 'hyundai-i20',
    title: 'Hyundai i20 (BC3) IMG 4103',
    author: 'Alexander Migl',
    licence: 'CC BY-SA 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
    source: 'https://commons.wikimedia.org/wiki/File:Hyundai_i20_(BC3)_IMG_4103.jpg',
  },
  {
    key: 'kia-picanto',
    title: '2024 Kia Picanto (JA) Auto Zuerich 2024 DSC 6486',
    author: 'Alexander-93',
    licence: 'CC BY-SA 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
    source:
      'https://commons.wikimedia.org/wiki/File:2024_Kia_Picanto_(JA)_Auto_Zuerich_2024_DSC_6486.jpg',
  },
  {
    key: 'mg-4',
    title: '(SGP-Singapore) Showcar MG4 EV No-plate 2024-09-14 - 2',
    author: 'S5A-0043',
    licence: 'CC BY 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by/4.0',
    source:
      'https://commons.wikimedia.org/wiki/File:(SGP-Singapore)_Showcar_MG4_EV_No-plate_2024-09-14_-_2.jpg',
  },
  {
    key: 'mg-5',
    title: 'MG5 Front view at Universitas Widyatama',
    author: 'MRWikiTankenTai',
    licence: 'CC BY-SA 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
    source: 'https://commons.wikimedia.org/wiki/File:MG5_Front_view_at_Universitas_Widyatama.jpg',
  },
  {
    key: 'mg-zs',
    title: '2021 MG ZS Exclusive T-GDi Automatic 1.0 Front',
    author: 'Vauxford',
    licence: 'CC BY-SA 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
    source:
      'https://commons.wikimedia.org/wiki/File:2021_MG_ZS_Exclusive_T-GDi_Automatic_1.0_Front.jpg',
  },
  {
    key: 'peugeot-208',
    title: '2020 Peugeot 208 GT Line PureTech 1.2 Front',
    author: 'Vauxford',
    licence: 'CC BY-SA 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
    source:
      'https://commons.wikimedia.org/wiki/File:2020_Peugeot_208_GT_Line_PureTech_1.2_Front.jpg',
  },
  {
    key: 'renault-clio',
    title:
      '2023 Renault Clio Evolution E-Tech - 1598cc 1.6 (145PS) Petrol Hybrid - Silver - 05-2024, Front',
    author: 'Harvey Bold',
    licence: 'CC BY 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by/4.0',
    source:
      'https://commons.wikimedia.org/wiki/File:2023_Renault_Clio_Evolution_E-Tech_-_1598cc_1.6_(145PS)_Petrol_Hybrid_-_Silver_-_05-2024,_Front.jpg',
  },
  {
    key: 'suzuki-swift',
    title: 'Suzuki Swift (2024) hybrid DSC 6076',
    author: 'Alexander-93',
    licence: 'CC BY-SA 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
    source: 'https://commons.wikimedia.org/wiki/File:Suzuki_Swift_(2024)_hybrid_DSC_6076.jpg',
  },
  {
    key: 'toyota-corolla',
    title:
      '2020 Toyota Corolla SE Upgrade Package Sedan in Classic Silver Metallic, front left, 2025-04-20',
    author: 'Elise240SX',
    licence: 'CC BY-SA 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
    source:
      'https://commons.wikimedia.org/wiki/File:2020_Toyota_Corolla_SE_Upgrade_Package_Sedan_in_Classic_Silver_Metallic,_front_left,_2025-04-20.jpg',
  },
  {
    key: 'toyota-hiace',
    title: 'Toyota Hiace Commuter Deluxe 2020 (cropped)',
    author: 'Captainmorlypogi1959',
    licence: 'CC BY-SA 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
    source:
      'https://commons.wikimedia.org/wiki/File:Toyota_Hiace_Commuter_Deluxe_2020_(cropped).jpg',
  },
  {
    key: 'toyota-yaris',
    title: '2021 Toyota Yaris TRD Sportivo 1.5 (Indonesia) front view 01',
    author: 'Andra Febrian',
    licence: 'CC BY-SA 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
    source:
      'https://commons.wikimedia.org/wiki/File:2021_Toyota_Yaris_TRD_Sportivo_1.5_(Indonesia)_front_view_01.jpg',
  },
  {
    key: 'volkswagen-caravelle',
    title: 'Volkswagen T6.1 IMG 3613',
    author: 'Alexander Migl',
    licence: 'CC BY-SA 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
    source: 'https://commons.wikimedia.org/wiki/File:Volkswagen_T6.1_IMG_3613.jpg',
  },
  {
    key: 'volkswagen-golf',
    title: '2020 Volkswagen Golf Life 1.0 Front',
    author: 'Vauxford',
    licence: 'CC BY-SA 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
    source: 'https://commons.wikimedia.org/wiki/File:2020_Volkswagen_Golf_Life_1.0_Front.jpg',
  },
  {
    key: 'volkswagen-polo',
    title: 'Volkswagen Polo VI (2021) IMG 5320',
    author: 'Alexander Migl',
    licence: 'CC BY-SA 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
    source: 'https://commons.wikimedia.org/wiki/File:Volkswagen_Polo_VI_(2021)_IMG_5320.jpg',
  },
  {
    key: 'volkswagen-t-roc',
    title: '2022 Volkswagen T-Roc Life',
    author: 'Vauxford',
    licence: 'CC BY-SA 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
    source: 'https://commons.wikimedia.org/wiki/File:2022_Volkswagen_T-Roc_Life.jpg',
  },
  {
    key: 'volkswagen-virtus',
    title: '2023 Volkswagen Virtus Topline front 20230520',
    author: 'Dairokkan9',
    licence: 'CC BY-SA 4.0',
    licenceUrl: 'https://creativecommons.org/licenses/by-sa/4.0',
    source:
      'https://commons.wikimedia.org/wiki/File:2023_Volkswagen_Virtus_Topline_front_20230520.jpg',
  },
];
