namespace CBHK.Probe
{
    /// <summary>
    /// geo.json 的夹具。它们只用来喂解析器与门禁，不是随程序发布的正式模型——
    /// 正式模型由发布包携带（见 ADR-0002），用户可以整个替换掉。
    /// </summary>
    internal static class ArmorStandFixtures
    {
        /// <summary>
        /// 10a：结构完整的盔甲架。六个姿态骨骼 + 底盘，坐标是像素（1 像素 = 1/16 格，Y 轴朝上，脚底为 0），
        /// 贴图按 64×64 图集占位——UV 只保证不重叠，不保证对得上任何一张真实贴图。
        /// 骨骼名就是"部位 → 骨骼"映射表的键，改名会让 <c>ArmorStandPart</c> 找不到对应骨骼。
        /// </summary>
        public const string ArmorStand =
            """
            {
              "format_version": "1.12.0",
              "minecraft:geometry": [
                {
                  "description": {
                    "identifier": "geometry.armor_stand",
                    "texture_width": 64,
                    "texture_height": 64,
                    "visible_bounds_width": 4,
                    "visible_bounds_height": 3,
                    "visible_bounds_offset": [
                      0,
                      1.5,
                      0
                    ]
                  },
                  "bones": [
                    {
                      "name": "base_plate",
                      "pivot": [
                        0,
                        0,
                        0
                      ],
                      "cubes": [
                        {
                          "origin": [
                            -6,
                            0,
                            -6
                          ],
                          "size": [
                            12,
                            1,
                            12
                          ],
                          "uv": [
                            0,
                            32
                          ]
                        }
                      ]
                    },
                    {
                      "name": "left_leg",
                      "pivot": [
                        1.9,
                        16,
                        0
                      ],
                      "cubes": [
                        {
                          "origin": [
                            0.9,
                            1,
                            -1
                          ],
                          "size": [
                            2,
                            15,
                            2
                          ],
                          "uv": [
                            32,
                            24
                          ]
                        }
                      ]
                    },
                    {
                      "name": "right_leg",
                      "pivot": [
                        -1.9,
                        16,
                        0
                      ],
                      "cubes": [
                        {
                          "origin": [
                            -2.9,
                            1,
                            -1
                          ],
                          "size": [
                            2,
                            15,
                            2
                          ],
                          "uv": [
                            40,
                            24
                          ]
                        }
                      ]
                    },
                    {
                      "name": "body",
                      "pivot": [
                        0,
                        16,
                        0
                      ],
                      "cubes": [
                        {
                          "origin": [
                            -6,
                            16,
                            -1.5
                          ],
                          "size": [
                            12,
                            3,
                            3
                          ],
                          "uv": [
                            0,
                            24
                          ]
                        }
                      ]
                    },
                    {
                      "name": "left_arm",
                      "pivot": [
                        5,
                        19,
                        0
                      ],
                      "cubes": [
                        {
                          "origin": [
                            5,
                            7,
                            -1
                          ],
                          "size": [
                            2,
                            12,
                            2
                          ],
                          "uv": [
                            32,
                            0
                          ]
                        }
                      ]
                    },
                    {
                      "name": "right_arm",
                      "pivot": [
                        -5,
                        19,
                        0
                      ],
                      "cubes": [
                        {
                          "origin": [
                            -7,
                            7,
                            -1
                          ],
                          "size": [
                            2,
                            12,
                            2
                          ],
                          "uv": [
                            40,
                            0
                          ]
                        }
                      ]
                    },
                    {
                      "name": "head",
                      "pivot": [
                        0,
                        19,
                        0
                      ],
                      "cubes": [
                        {
                          "origin": [
                            -2,
                            19,
                            -2
                          ],
                          "size": [
                            4,
                            8,
                            4
                          ],
                          "uv": [
                            0,
                            0
                          ]
                        }
                      ]
                    }
                  ]
                }
              ]
            }
            """;

        /// <summary>
        /// 10b：把容易读错的东西都塞进去——mirror、inflate、逐面 UV、骨骼 rotation、parent，
        /// 外加一个不认识的骨头字段和一个 animations / particle_effects 块。
        /// 解析器要能读全，也要把它们如实报出来。
        /// </summary>
        public const string Variant =
            """
            {
              "format_version": "1.21.0",
              "minecraft:geometry": [
                {
                  "description": {
                    "identifier": "geometry.armor_stand_variant",
                    "texture_width": 64,
                    "texture_height": 64
                  },
                  "bones": [
                    {
                      "name": "body",
                      "pivot": [0, 16, 0],
                      "rotation": [0, 0, 2.5],
                      "cubes": [
                        {
                          "origin": [-6, 16, -1.5],
                          "size": [12, 3, 3],
                          "inflate": 0.25,
                          "mirror": true,
                          "uv": [0, 24],
                          "uv_size": [12, 3]
                        },
                        {
                          "origin": [-6, 19, -1.5],
                          "size": [12, 2, 3],
                          "uv": {
                            "north": { "uv": [0, 0], "uv_size": [12, 2] },
                            "south": { "uv": [24, 0], "uv_size": [12, 2] },
                            "east": { "uv": [12, 0], "uv_size": [3, 2] },
                            "west": { "uv": [15, 0], "uv_size": [3, 2] },
                            "up": { "uv": [12, 2], "uv_size": [12, 3] },
                            "down": { "uv": [0, 2], "uv_size": [12, 3] }
                          }
                        }
                      ]
                    },
                    {
                      "name": "head",
                      "parent": "body",
                      "pivot": [0, 19, 0],
                      "cubes": [
                        {
                          "origin": [-2, 19, -2],
                          "size": [4, 8, 4],
                          "uv": [0, 0]
                        }
                      ]
                    },
                    {
                      "name": "decor",
                      "parent": "head",
                      "pivot": [0, 27, 0],
                      "custom_flag": "模组自己加的键",
                      "cubes": []
                    }
                  ],
                  "animations": {
                    "wave": { "loop": true }
                  },
                  "particle_effects": {
                    "sparkle": { "effect": "minecraft:basic_flame_particle" }
                  }
                }
              ]
            }
            """;

        /// <summary>
        /// 10c：结构合法，但少了 head。解析器只负责如实读出“没有这个骨骼”，
        /// 缺哪个部位算错误是映射层（04）的判断，不是解析器的。
        /// </summary>
        public const string MissingHead =
            """
            {
              "format_version": "1.12.0",
              "minecraft:geometry": [
                {
                  "description": {
                    "identifier": "geometry.armor_stand_no_head",
                    "texture_width": 64,
                    "texture_height": 64
                  },
                  "bones": [
                    { "name": "base_plate", "pivot": [0, 0, 0], "cubes": [ { "origin": [-6, 0, -6], "size": [12, 1, 12], "uv": [0, 32] } ] },
                    { "name": "left_leg", "pivot": [1.9, 16, 0], "cubes": [ { "origin": [0.9, 1, -1], "size": [2, 15, 2], "uv": [32, 24] } ] },
                    { "name": "right_leg", "pivot": [-1.9, 16, 0], "cubes": [ { "origin": [-2.9, 1, -1], "size": [2, 15, 2], "uv": [40, 24] } ] },
                    { "name": "body", "pivot": [0, 16, 0], "cubes": [ { "origin": [-6, 16, -1.5], "size": [12, 3, 3], "uv": [0, 24] } ] },
                    { "name": "left_arm", "pivot": [5, 19, 0], "cubes": [ { "origin": [5, 7, -1], "size": [2, 12, 2], "uv": [32, 0] } ] }
                  ]
                }
              ]
            }
            """;

        /// <summary>10d：语法就坏掉的文件（bones 的方括号没闭合），必须被挡在解析器门口。</summary>
        public const string Broken =
            """
            {
              "format_version": "1.12.0",
              "minecraft:geometry": [
                { "bones": [ } ]
              ]
            }
            """;
    }
}
