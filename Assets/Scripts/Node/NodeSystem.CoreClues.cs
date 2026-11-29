using System.Collections;
using UnityEngine;

public partial class NodeSystem
{
    private bool _clueVisitCompleting;

    private IEnumerator CompleteVisitWithClue(FieldObservation observation)
    {
        int floor = CurrentFloor;
        int node = CurrentNodeNumber;
        bool combat = CurrentRoomType == RoomType.Combat || CurrentRoomType == RoomType.Elite;
        observation = observation.ForEncounter(combat);
        // 서비스 OnExit는 닫기보다 먼저 호출된다. 뒷화면 입력 대기를 유지한다.
        while (IsAnyBlockingPanelOpen() || GameplayInputGate.IsBlocked) yield return null;
        var session = RunSessionManager.Instance;
        while (!session.TryRecordLocationObservation(observation, floor, node, out _))
        {
            bool retry = false;
            PostBattleObservationPanel.ShowSaveFailure(() => retry = true);
            yield return new WaitUntil(() => retry);
        }
        PostBattleObservationPanel.Show(observation.title, observation.screenText, observation.imageName, FinishCurrentVisit);
    }
}
