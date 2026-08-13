import unittest

from FSM_task_contract import (
    RESULT_CONFIRMED,
    RESULT_UNCLEAR,
    compose_fsm_task,
    compose_final_serve_task,
    compose_pixel_task,
    compose_step_task,
    parse_fsm_task,
    parse_final_serve_task,
    relabel_fsm_steps,
)


class FSMTaskContractTests(unittest.TestCase):
    def test_final_serve_contract_hides_number_until_customer_search(self):
        self.assertEqual(
            compose_final_serve_task("LOOK_AT_ORDER_MONITOR"),
            "look at order monitor TASK_STAGE=LOOK_AT_ORDER_MONITOR",
        )
        self.assertEqual(
            compose_final_serve_task("LOOK_AT_SERVING_TRAY"),
            "acquire serving tray TASK_STAGE=LOOK_AT_SERVING_TRAY",
        )
        search = compose_final_serve_task("SEARCH_CUSTOMER", 7)
        self.assertEqual(search, "serve customer 7 TASK_STAGE=SEARCH_CUSTOMER")
        self.assertEqual(parse_final_serve_task(search), ("SEARCH_CUSTOMER", 7))

    def test_final_serve_contract_rejects_number_leak_and_missing_memory(self):
        with self.assertRaises(ValueError):
            compose_final_serve_task("LOOK_AT_ORDER_MONITOR", 7)
        with self.assertRaises(ValueError):
            compose_final_serve_task("SEARCH_CUSTOMER")
        with self.assertRaises(ValueError):
            parse_final_serve_task(
                "serve customer 7 TASK_STAGE=LOOK_AT_ORDER_MONITOR"
            )

    def test_three_stage_tray_pickup_contract(self):
        for stage in (
            "LOOK_AT_ORDER_MONITOR",
            "LOOK_AT_SERVING_TRAY",
            "PICKUP_SERVING_TRAY",
        ):
            value = compose_fsm_task("serve customer 3", stage, RESULT_UNCLEAR)
            self.assertEqual(parse_fsm_task(value)[1], stage)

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

    # ──────── 픽셀 계약 (서빙 재라벨링 A안, 2026-08-12) ────────

    def test_compose_pixel_task_omits_vlm_result(self):
        value = compose_pixel_task(
            "serve customer 7 TASK_STAGE=SERVE VLM_RESULT=TARGET_CONFIRMED",
            "SEARCH_CUSTOMER",
        )
        self.assertEqual(value, "serve customer 7 TASK_STAGE=SEARCH_CUSTOMER")
        # 서버 검증(parse)이 픽셀 계약을 받아들이고 결과는 빈 문자열이어야 한다.
        self.assertEqual(
            parse_fsm_task(value), ("serve customer 7", "SEARCH_CUSTOMER", "")
        )

    def test_pixel_contract_rejects_judgement_stages(self):
        # 판정 산물 단계(CHECK_NUMBER 등)는 픽셀 계약에 존재하지 않아야 한다 —
        # 재라벨 버그가 조용히 새 계약으로 새는 것을 여기서 끊는다.
        with self.assertRaises(ValueError):
            compose_pixel_task("serve customer 7", "CHECK_NUMBER")
        # 수거 단계도 픽셀 계약이 아니다 (수거는 기존 계약 유지).
        with self.assertRaises(ValueError):
            parse_fsm_task("collect tray TASK_STAGE=RETURN_TRAY")

    def test_serve_pixel_relabel_removes_judgement_axis(self):
        manifest = {
            "taskType": "serve",
            "normalizedInstruction": "serve customer 7",
            "success": True,
        }
        steps = [
            # 픽업 전 — 라벨러가 뭐라고 적었든 ACQUIRE가 되어야 한다.
            {"frameIndex": 1, "taskStage": "ACQUIRE_SERVING_TRAY",
             "vlmResult": RESULT_UNCLEAR, "hasAction": True},
            # 픽업 성공 프레임 — 행동 조건이 '집기'이므로 ACQUIRE 유지.
            {"frameIndex": 2, "taskStage": "ACQUIRE_SERVING_TRAY",
             "vlmResult": RESULT_UNCLEAR, "hasAction": True,
             "interaction": {"interactionType": "pickup", "succeeded": True}},
            # 거부 프레임(정답 누수 지점) — NOT_CONFIRMED가 지워지고 SEARCH가 되어야 한다.
            {"frameIndex": 3, "taskStage": "SEARCH_CUSTOMER",
             "vlmResult": "TARGET_NOT_CONFIRMED", "hasAction": True},
            # 확정·서빙 프레임 — CONFIRMED/SERVE도 지워지고 SEARCH가 되어야 한다.
            {"frameIndex": 4, "taskStage": "SERVE",
             "vlmResult": RESULT_CONFIRMED, "hasAction": True},
            {"frameIndex": 5, "taskStage": "DONE", "vlmResult": RESULT_CONFIRMED,
             "isTerminalObservation": True, "hasAction": False},
        ]
        events = [
            {"frameIndex": 2, "eventType": "interaction_pickup", "succeeded": True},
            {"frameIndex": 4, "eventType": "interaction_serve", "succeeded": True},
        ]

        relabeled = relabel_fsm_steps(manifest, steps, events, serve_pixel=True)

        self.assertEqual(
            [s["taskStage"] for s in relabeled],
            ["ACQUIRE_SERVING_TRAY", "ACQUIRE_SERVING_TRAY",
             "SEARCH_CUSTOMER", "SEARCH_CUSTOMER", "DONE"],
        )
        self.assertTrue(all(s["vlmResult"] == "" for s in relabeled))
        # 최종 문자열에 판정 토큰이 한 글자도 남지 않아야 한다.
        for step in relabeled:
            task = compose_step_task(manifest, step)
            self.assertNotIn("VLM_RESULT", task)
            self.assertNotIn("CONFIRMED", task)

    def test_serve_pixel_off_keeps_legacy_labels(self):
        # 플래그를 끄면 기존 재라벨 결과와 완전히 같아야 한다 — 기존 경로 보존 검증.
        manifest = {
            "taskType": "serve",
            "normalizedInstruction": "serve customer 1",
            "success": True,
        }
        steps = [{"frameIndex": 10, "taskStage": "SERVE",
                  "vlmResult": RESULT_CONFIRMED, "hasAction": True}]
        legacy = relabel_fsm_steps(manifest, steps, [])
        self.assertEqual(legacy[0]["vlmResult"], RESULT_CONFIRMED)
        self.assertIn(
            "VLM_RESULT=TARGET_CONFIRMED",
            compose_step_task(manifest, legacy[0]),
        )


if __name__ == "__main__":
    unittest.main()
