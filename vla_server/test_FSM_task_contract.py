import unittest

from FSM_task_contract import (
    RESULT_CONFIRMED,
    RESULT_UNCLEAR,
    compose_fsm_task,
    parse_fsm_task,
    relabel_fsm_steps,
)


class FSMTaskContractTests(unittest.TestCase):
    def test_compose_replaces_existing_suffix(self):
        value = compose_fsm_task(
            "serve customer 7 TASK_STAGE=SEARCH_CUSTOMER "
            "VLM_RESULT=TARGET_UNCLEAR",
            "APPROACH_CUSTOMER",
            RESULT_CONFIRMED,
        )
        self.assertEqual(
            value,
            "serve customer 7 TASK_STAGE=APPROACH_CUSTOMER "
            "VLM_RESULT=TARGET_CONFIRMED",
        )
        self.assertEqual(
            parse_fsm_task(value),
            ("serve customer 7", "APPROACH_CUSTOMER", RESULT_CONFIRMED),
        )

    def test_successful_serve_event_repairs_action_stage(self):
        manifest = {
            "taskType": "serve",
            "normalizedInstruction": "serve customer 1",
            "success": True,
        }
        steps = [
            {
                "frameIndex": 10,
                "taskStage": "RECHECK_TARGET",
                "vlmResult": RESULT_UNCLEAR,
                "hasAction": True,
            },
            {
                "frameIndex": 11,
                "taskStage": "DONE",
                "vlmResult": RESULT_UNCLEAR,
                "isTerminalObservation": True,
                "hasAction": False,
            },
        ]
        events = [
            {
                "frameIndex": 10,
                "eventType": "interaction_serve",
                "succeeded": True,
            }
        ]

        relabeled = relabel_fsm_steps(manifest, steps, events)

        self.assertEqual(relabeled[0]["taskStage"], "SERVE")
        self.assertEqual(relabeled[0]["vlmResult"], RESULT_CONFIRMED)
        self.assertEqual(relabeled[1]["taskStage"], "DONE")
        self.assertEqual(steps[0]["taskStage"], "RECHECK_TARGET")

    def test_legacy_collect_uses_only_recorded_visual_evidence(self):
        manifest = {
            "taskType": "collect_and_return_tray",
            "normalizedInstruction": "collect and return the tray",
            "success": True,
        }
        steps = [
            {
                "frameIndex": 0,
                "taskStage": "find_empty_tray",
                "vlmResult": "",
                "candidateOracle": [
                    {
                        "visible": True,
                        "screenDirection": "center",
                        "isEmpty": True,
                        "canCollect": True,
                    }
                ],
                "hasAction": True,
            },
            {
                "frameIndex": 1,
                "taskStage": "return_resolved_tray",
                "vlmResult": "",
                "targetLocked": True,
                "targetVisible": False,
                "hint": "not_visible",
                "hasAction": True,
            },
            {
                "frameIndex": 2,
                "taskStage": "return_resolved_tray",
                "vlmResult": "",
                "targetLocked": True,
                "targetVisible": True,
                "hint": "center",
                "hasAction": True,
            },
            {
                "frameIndex": 3,
                "taskStage": "terminal",
                "vlmResult": "",
                "targetLocked": True,
                "isTerminalObservation": True,
                "hasAction": False,
            },
        ]

        relabeled = relabel_fsm_steps(manifest, steps, [])

        self.assertEqual(relabeled[0]["taskStage"], "CHECK_EMPTY_TRAY")
        self.assertEqual(relabeled[0]["vlmResult"], RESULT_CONFIRMED)
        self.assertEqual(relabeled[1]["taskStage"], "SEARCH_TRAY_STATION")
        self.assertEqual(relabeled[1]["vlmResult"], RESULT_UNCLEAR)
        self.assertEqual(relabeled[2]["taskStage"], "CHECK_TRAY_STATION")
        self.assertEqual(relabeled[2]["vlmResult"], RESULT_CONFIRMED)
        self.assertEqual(relabeled[3]["taskStage"], "DONE")


if __name__ == "__main__":
    unittest.main()
