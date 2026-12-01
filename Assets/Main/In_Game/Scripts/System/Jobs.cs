using UnityEngine;

// 직업 효과 (JobData의 직업을 실제 수치로). 고른 직업 = GameManager.SelectedJob
//  (v135 시트 '직업' 탭 수정 반영)
//  (v193 밸런스: 공돌이 포탑 공격력 +15%, 헬스 +60%, 백수 50~250, 사업가 상점 +10%, 학생 -20%, 졷 윅 체력 -10%)
//  J01 공돌이     : 포탑 설치·강화 비용 -30% (포탑 관련만, 엘리트 상점은 할인 없음). 무기로 직접 공격 불가 (스킬은 가능)
//  J02 헬스 중독자 : 최대 체력 +50%, 포탑 1개만 설치 (판매는 가능, 70% 환불)
//  J03 돈 많은 백수: 웨이브가 끝날 때마다 0~200 골드 무작위 (전용 재능은 아직 없음)
//  J04 사이보그   : 모든 공격 자동 (자동 조준·사격, v183 AutoAim), 수동 조준 불가. 이동·스킬·포탑은 직접
//  J05 사업가     : 보유 골드 1당 피해 +0.01% (최대 +100% = 10,000 골드). 플레이어·포탑 모두
//  J06 학생       : 포탑·강화·엘리트 상점 비용 -10%, 얻는 골드 -10%
//  J07 졷 윅      : 무기 칸 3개 (기본 2개), 재장전 시간 -20%
//  J08 대통령     : 무기로 직접 공격 불가, 경호실장 둘이 권총을 들고 따라다니며 자동 조준·사격·재장전. 상점에선 권총(HG) 강화만 (새 무기 없음) → 경호실장 총, 경호실장 추가 300G (최대 5명) (v188)
public static class Jobs
{
    public const string Engineer = "J01", Gym = "J02", Rich = "J03", Cyborg = "J04",
                        Business = "J05", Student = "J06", Wick = "J07", President = "J08";

    public static string Code
    {
        get
        {
            JobData.Job j = GameManager.Instance != null ? JobData.Get(GameManager.Instance.SelectedJob) : null;
            return j != null ? j.code : "";
        }
    }
    public static bool Is(string code) => Code == code;

    // v193 직업 밸런스: 학생 할인 -20%, 사업가는 엘리트 상점 +10% (돈으로 패는 대신 비싸게 삼)
    public static float TurretCostMul => Is(Engineer) ? 0.7f : Is(Student) ? 0.8f : 1f;
    public static float ShopPriceMul => Is(Student) ? 0.8f : Is(Business) ? 1.1f : 1f;
    public static float TurretDamageMul => Is(Engineer) ? 1.15f : 1f;   // v193 공돌이: 포탑 공격력 +15%
    public static float EngineerRangeMul = 1.3f;
    public static float TurretRangeMul => Is(Engineer) ? EngineerRangeMul : 1f;   // v208 공돌이: 포탑 사거리·범위 +30% (원거리 몹 사거리 8m > 기본 포탑 7.5m라 손 쓸 수단이 없었음)
    public static float GoldGainMul => Is(Student) ? 0.9f : 1f;
    public static float MaxHpMul => Is(Gym) ? 1.6f : Is(Wick) ? 0.9f : 1f;   // v193 헬스 +60%, 졷 윅 -10%
    public static int TurretLimit => Is(Gym) ? 1 : int.MaxValue;
    public const int RichBonusMin = 50, RichBonusMax = 250;   // v193 0~200 → 50~250
    public static int WaveBonusGold => Is(Rich) ? Random.Range(RichBonusMin, RichBonusMax + 1) : 0; // 부를 때마다 새로 뽑음
    public static float MoveSpeedMul => 1f;
    public static int WeaponSlots => Is(Wick) ? 3 : 2;
    public static float ReloadTimeMul => Is(Wick) ? 0.8f : 1f;
    // v147: 테스트 모드에서는 직업과 상관없이 무기 사용 가능 (공돌이·대통령으로 무기 테스트할 때 막히지 않게)
    public static bool CanUseWeapons => PlayerWeaponManager.TestModeAllWeapons || (!Is(President) && !Is(Engineer));
    public static bool AutoAim => Is(Cyborg);
    // v183 상점에서 무기를 살 수 있는가 (대통령은 경호실장용 권총만)
    public static bool CanBuyWeapons => CanUseWeapons || Is(President);
    public static bool WeaponAllowed(PlayerWeaponData d) => !Is(President) || PlayerWeaponManager.TestModeAllWeapons || (d != null && d.Category == "HG");

    // 사업가: 보유 골드 1당 +0.01% (100골드당 +1%), 최대 +100%
    public const float BusinessGoldPerPct = 100f, BusinessMaxPct = 100f;
    public static float DamageMul
    {
        get
        {
            if (!Is(Business) || GoldManager.Instance == null) return 1f;
            return 1f + Mathf.Min(BusinessMaxPct, GoldManager.Instance.Gold / BusinessGoldPerPct) / 100f;
        }
    }

    // 직업을 반영한 가격 (올림)
    public static int TurretPrice(int baseCost) => Mathf.CeilToInt(baseCost * TurretCostMul);
    public static int ShopPrice(int baseCost) => Mathf.CeilToInt(baseCost * ShopPriceMul);
}
