# multilingual-e5-base provenance and license

The original model `intfloat/multilingual-e5-base` declares the **MIT** license in its [model card at the pinned revision](https://huggingface.co/intfloat/multilingual-e5-base/blob/d128750597153bb5987e10b1c3493a34e5a4502a/README.md).

The GGUF Q8_0 conversion used for the historical E5-base baseline is published by [keisuke-miyako](https://huggingface.co/keisuke-miyako/multilingual-e5-base-gguf-q8_0/tree/f9d31a534c1f17dd08be3b13a14f358610ad1de5). That revision identifies the upstream model but contains no separate LICENSE file or SPDX license field. The license recorded for that artifact is the upstream model's declaration; this repository does not invent a separate license statement for the quantizer.

The current preparation defaults select Qwen3 embeddings rather than this E5 artifact. E5 remains an available adapter profile and a preserved historical baseline; its weights are not bundled in this Git repository. The exact E5 artifact, source revisions, size and SHA-256 are recorded in [embedding-model-e5-base-baseline-metadata.json](../../../validation/embedding-model-e5-base-baseline-metadata.json).

The historical download remains pinned to [multilingual-e5-base-Q8_0.gguf](https://huggingface.co/keisuke-miyako/multilingual-e5-base-gguf-q8_0/resolve/f9d31a534c1f17dd08be3b13a14f358610ad1de5/multilingual-e5-base-Q8_0.gguf) with SHA-256 `dc1414a859deff8e3bdd22f70e5f81b2fad7566605f0107d35574408720bc104` and size 303,138,656 bytes. These identifiers do not verify the current Qwen3 model.
