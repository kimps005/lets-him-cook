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
                "frameIndex": 2,
                "taskStage": "return_resolved_tray",
                "vlmResult": "",
                "targetLocked": True,
                "targetVisible": False,
                "hint": "not_visible",
                "hasAction": True,
            },
            {
                "frameIndex": 3,
                "taskStage": "return_resolved_tray",
                "vlmResult": "",
                "targetLocked": True,
                "targetVisible": True,
                "hint": "center",
                "hasAction": True,
            },
            {
                "frameIndex": 4,
                "taskStage": "return_resolved_tray",
                "vlmResult": "",
                "targetLocked": True,
                "targetVisible": True,
                "hint": "center",
                "hasAction": True,
            },
            {
                "frameIndex": 5,
                "taskStage": "terminal",
                "vlmResult": "",
                "targetLocked": True,
                "isTerminalObservation": True,
                "hasAction": False,
            },
        ]

        relabeled = relabel_fsm_steps(manifest, steps, [])

        self.assertEqual(relabeled[0]["taskStage"], "CHECK_EMPTY_TRAY")
        self.assertEqual(relabeled[0]["vlmResult"], RESULT_UNCLEAR)
        self.assertEqual(relabeled[1]["taskStage"], "APPROACH_EMPTY_TRAY")
        self.assertEqual(relabeled[1]["vlmResult"], RESULT_CONFIRMED)
        self.assertEqual(relabeled[2]["taskStage"], "SEARCH_TRAY_STATION")
        self.assertEqual(relabeled[2]["vlmResult"], RESULT_UNCLEAR)
        self.assertEqual(relabeled[3]["taskStage"], "CHECK_TRAY_STATION")
        self.assertEqual(relabeled[3]["vlmResult"], RESULT_UNCLEAR)
        self.assertEqual(relabeled[4]["taskStage"], "RETURN_TRAY")
        self.assertEqual(relabeled[4]["vlmResult"], RESULT_CONFIRMED)
        self.assertEqual(relabeled[5]["taskStage"], "DONE")

    def test_impossible_check_confirmed_pair_is_rejected(self):
        with self.assertRaisesRegex(ValueError, "만들 수 없는"):
            compose_fsm_task(
                "collect and return the tray",
                "CHECK_EMPTY_TRAY",
                RESULT_CONFIRMED,
            )

    def test_task_family_stage_mismatch_is_rejected(self):
        with self.assertRaisesRegex(ValueError, "서빙 명령에 수거 단계"):
            compose_fsm_task(
                "serve customer 3",
                "SEARCH_EMPTY_TRAY",
                RESULT_UNCLEAR,
            )

    def test_collect_search_not_confirmed_is_rejected(self):
        with self.assertRaisesRegex(ValueError, "만들 수 없는"):
            compose_fsm_task(
                "collect and return the tray",
                "SEARCH_EMPTY_TRAY",
                "TARGET_NOT_CONFIRMED",
            )

    def test_legacy_success_backfills_reachable_serve_tail(self):
        manifest = {
            "taskType": "serve",
            "normalizedInstruction": "serve customer 4",
            "success": True,
        }
        steps = [
            {
                "frameIndex": index,
                "taskStage": "SEARCH_CUSTOMER",
                "vlmResult": RESULT_UNCLEAR,
                "hasAction": True,
            }
            for index in range(9)
        ]
        events = [
            {
                "frameIndex": 8,
                "eventType": "interaction_serve",
                "succeeded": True,
            }
        ]

        relabeled = relabel_fsm_steps(manifest, steps, events)

        self.assertEqual(relabeled[1]["taskStage"], "CHECK_NUMBER")
        self.assertEqual(relabeled[1]["vlmResult"], RESULT_UNCLEAR)
        self.assertEqual(relabeled[2]["taskStage"], "TARGET_CONFIRMED")
        self.assertTrue(
            all(
                step["taskStage"] == "APPROACH_CUSTOMER"
                and step["vlmResult"] == RESULT_CONFIRMED
                for step in relabeled[3:8]
            )
        )
        self.assertEqual(relabeled[8]["taskStage"], "SERVE")


if __name__ == "__main__":
    unittest.main()
