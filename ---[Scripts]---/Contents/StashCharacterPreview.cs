using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Scripts.Contents
{
    /*
     * File : StashCharacterPreview.cs
     * Desc : 스태시 씬의 PMC 미리보기 오브젝트에 붙인다. (MapSelectScene.SpawnPreview와 같은 방식)
     *        - 장착 방어구(Managers.Game.CurrentArmor)를 CharacterPreviewEquipment에 반영한다.
     *        - 인벤토리에서 장비를 바꾸면 0.2초 안에 자동 갱신된다. (이벤트 결합 없이 서명 비교)
     *        - 이 캐릭터를 비추는 카메라의 RenderTexture를 InfoPanel의 RawImage에 연결한다. (에디터 작업)
     */
    public class StashCharacterPreview : MonoBehaviour
    {
        const float PollInterval = 0.2f;

        CharacterPreviewEquipment _equip;
        string _signature;
        float _nextPoll;

        void Awake()
        {
            _equip = GetComponentInChildren<CharacterPreviewEquipment>(true);
            if (_equip == null)
                Debug.LogWarning("[StashCharacterPreview] CharacterPreviewEquipment가 없습니다. PMC 프리팹/오브젝트에 붙어 있는지 확인하세요.");
        }

        void Start() => Refresh();

        void Update()
        {
            if (Time.unscaledTime < _nextPoll) return;
            _nextPoll = Time.unscaledTime + PollInterval;
            Refresh();
        }

        void Refresh()
        {
            if (_equip == null || Managers.Game == null || Managers.Game.CurrentArmor == null) return;

            var armors = new List<ArmorItemData>();
            foreach (ArmorItemData a in Managers.Game.CurrentArmor.Values)
                if (a != null) armors.Add(a);

            armors.Sort((x, y) => x.id.CompareTo(y.id));
            StringBuilder sb = new StringBuilder();
            foreach (ArmorItemData a in armors) sb.Append(a.id).Append(',');

            string sig = sb.ToString();
            if (sig == _signature) return;   // 변경 없음

            _signature = sig;
            _equip.ApplyArmor(armors);
        }
    }
}