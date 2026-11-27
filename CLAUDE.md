# Project_D 작업 메모 (Claude용, 한 줄씩)

- 답은 한국어로 짧게. 버전마다 CHANGELOG.md(CRLF) + BuildInfo.Version + `_backup_before_vNNN` 백업.
- 파일을 고칠 때 줄바꿈(CRLF)·BOM을 원본대로 유지할 것 (파이썬 텍스트 모드로 쓰면 LF로 바뀌어 diff 전체가 바뀜).
- C# 문자열 보간 안에서 `global::`는 괄호로 감쌀 것: `{(global::X.Y)}` (CS0103).
- 데이터는 구글 시트가 원본. 시트를 고치면 CSV도 같이 고치고, Unity에서 Tools/CSV 데이터 생성/0 실행해야 에셋에 반영됨.
- Weapon_Data 시트에는 무기 묶음 사이 빈 줄이 있어 CSV 줄 번호와 시트 줄 번호가 다름 → 코드명으로 시트 줄을 찾을 것.
- 시트 batchUpdate의 fields는 `userEnteredFormat.textFormat`처럼 점으로 (괄호 묶음 X).
- 포탑의 TurretAI는 자식에 있을 수 있음 → GetComponentInChildren으로 찾기. 포탑 피해의 attacker는 포탑 루트(Health).
- 재능 새 효과는 TalentLab.cs처럼 별도 파일 + PlayerAugments.IsKnownEffect/AddComponent 두 곳만 연결.
- AI 이미지로 팔·머리 조각을 자동 조립하는 방식은 이음매가 어색해 보류 (사람이 직접 조립해야 함).
- 렉 제보가 오면 먼저 F7 진단 화면(가장 느린 프레임)으로 실제 렉인지 확인할 것.
- 게임 시간(Time.timeScale)을 연출로 멈추지 말 것 (멀티 대비, 히트스톱은 v196에서 제거).
- 시트 행 번호는 grep -n 줄 번호가 아니라 csv로 읽은 행 순서+1 (셀 안 줄바꿈 때문에 어긋남). 쓰기 전에 그 행의 코드를 먼저 읽어 확인.
- 포탑 강화 부품은 Tools/turret_parts로 만듦: 프리팹 실측 좌표 + 전용 도트 텍스처 + 오프라인 렌더로 정렬 확인 → JSON (기본 도형에 포탑 아틀라스 씌우기 X).
- 포탑 머리(TR020_Top 등)는 가로·세로 크기가 달라 자식이 돌면 찌그러짐 → '부품 뿌리'(역크기)를 거쳐 붙일 것.
- 기믹 피해를 주며 몹 목록을 돌 때는 복사본 배열로 (죽음 알림에서 다른 기믹이 같은 목록을 다시 채움).
- 코드를 기기에 쓴 뒤엔 Unity에서 Ctrl+R(새로고침) → 게임 오른쪽 위 버전이 새 번호인지 보고 나서 화면 확인 (안 하면 옛 빌드를 보게 됨).
