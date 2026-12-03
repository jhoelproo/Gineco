import { atender } from "./cuentas.ts";

const configuracion = {
  url: "https://gineco.test",
  publica: "publica-qa",
  servicio: "servidor-qa",
};
const alias = "ficticia@cuentas.gineco.invalid";
const medico = {
  exequatur: "Med-001",
  nombre: "Médica ficticia",
  administrador: false,
};
const administrador = { ...medico, administrador: true };

function igual(actual: unknown, esperado: unknown) {
  if (JSON.stringify(actual) !== JSON.stringify(esperado)) {
    throw new Error(
      `Se esperaba ${JSON.stringify(esperado)}, llegó ${
        JSON.stringify(actual)
      }`,
    );
  }
}

function llamar(
  datos: unknown,
  pedir: typeof fetch,
  token?: string,
  estacion?: string,
) {
  const headers = new Headers();
  if (token) headers.set("Authorization", `Bearer ${token}`);
  if (estacion) headers.set("x-gineco-estacion", estacion);
  return atender(
    new Request("https://gineco.test/funcion", {
      method: "POST",
      body: JSON.stringify(datos),
      headers,
    }),
    configuracion,
    pedir,
  );
}

Deno.test("El acceso compartido usa el alias central y nunca confía en user_metadata", async () => {
  let llamadas = 0;
  const actualizado = {
    ...medico,
    nombre: "Nombre actualizado",
    exequaturesAnteriores: ["med-000"],
  };
  const pedir: typeof fetch = (ruta, opciones) => {
    llamadas++;
    if (String(ruta).endsWith("gineco_datos_cuenta")) {
      igual(JSON.parse(String(opciones?.body)), { alias_correo: alias });
      igual(
        new Headers(opciones?.headers).get("apikey"),
        configuracion.servicio,
      );
      return Promise.resolve(Response.json(actualizado));
    }
    if (String(ruta).endsWith("gineco_alias_cuenta")) {
      igual(JSON.parse(String(opciones?.body)), {
        identificador: "med-001",
        reservar: false,
      });
      return Promise.resolve(Response.json(alias));
    }
    igual(new Headers(opciones?.headers).get("apikey"), configuracion.publica);
    igual(JSON.parse(String(opciones?.body)), {
      email: alias,
      password: "ficticia",
    });
    return Promise.resolve(
      Response.json({
        access_token: "sesion-ficticia",
        user: {
          user_metadata: { gineco: { ...medico, administrador: true } },
          app_metadata: { gineco: { ...medico, exequatur: "med-000" } },
        },
      }),
    );
  };
  for (
    const identidad of [
      { exequatur: " MED-001 " },
      { usuario: " MED-001 ", exequatur: "MATRÍCULA" },
    ]
  ) {
    const respuesta = await llamar({
      accion: "entrar",
      ...identidad,
      clave: "ficticia",
    }, pedir);
    igual(respuesta.status, 200);
    igual(await respuesta.json(), {
      medico: actualizado,
      token: "sesion-ficticia",
    });
  }
  igual(llamadas, 6);
});

Deno.test("Las sugerencias requieren la credencial del puesto y acotan el prefijo antes de consultar", async () => {
  const solicitar = () => Promise.reject(new Error("Consulta inesperada"));
  const datos = { accion: "sugerir", prefijo: "Med" };
  igual((await llamar(datos, solicitar, "sesion-qa")).status, 403);
  igual(
    (await llamar(datos, solicitar, undefined, "x".repeat(257))).status,
    403,
  );
  for (const prefijo of [undefined, null, 12, "", "  m  ", "x".repeat(81)]) {
    const respuesta = await llamar(
      { ...datos, prefijo },
      solicitar,
      undefined,
      "consulta-qa",
    );
    igual(respuesta.status, 400);
    igual(await respuesta.json(), {});
  }
});

Deno.test("Las sugerencias delegan la autorización del puesto al RPC privado", async () => {
  let resultado: { usuario: string; nombre: string }[] | null = null;
  const pedir: typeof fetch = (ruta, opciones) => {
    igual(String(ruta).endsWith("/rest/v1/rpc/gineco_sugerir_cuentas"), true);
    const cabeceras = new Headers(opciones?.headers);
    igual(cabeceras.get("Authorization"), "Bearer servidor-qa");
    igual(cabeceras.get("x-gineco-estacion"), "consulta-qa");
    igual(JSON.parse(String(opciones?.body)), { prefijo: "Me" });
    return Promise.resolve(Response.json(resultado));
  };
  const datos = { accion: "sugerir", prefijo: " Me " };
  const denegada = await llamar(datos, pedir, undefined, "consulta-qa");
  igual(denegada.status, 403);
  igual(await denegada.json(), {});

  for (
    const coincidencias of [
      [],
      [{ usuario: "MED-001", nombre: "Médica ficticia" }],
    ]
  ) {
    resultado = coincidencias;
    const respuesta = await llamar(datos, pedir, undefined, "consulta-qa");
    igual(respuesta.status, 200);
    igual(respuesta.headers.get("Cache-Control"), "no-store");
    igual(await respuesta.json(), { usuarios: coincidencias });
  }
});

Deno.test("La lista y la edición solo se ejecutan con un administrador vigente", async () => {
  let rol = medico;
  let autorizacionVencida = false;
  let invocaciones = 0;
  let resultadoEdicion = 200;
  const pedir: typeof fetch = (ruta, opciones) => {
    if (String(ruta).endsWith("/auth/v1/user")) {
      return Promise.resolve(Response.json({
        app_metadata: { gineco: rol },
        user_metadata: { gineco: administrador },
      }, { status: autorizacionVencida ? 403 : 200 }));
    }
    invocaciones++;
    const cabeceras = new Headers(opciones?.headers);
    igual(cabeceras.get("Authorization"), "Bearer servidor-qa");
    if (String(ruta).endsWith("gineco_listar_cuentas")) {
      return Promise.resolve(Response.json([medico, administrador]));
    }
    igual(String(ruta).endsWith("gineco_editar_datos_cuenta"), true);
    igual(JSON.parse(String(opciones?.body)), {
      actual: "med-001",
      nuevo: "med-002",
      visible: "MED-002",
      nuevo_nombre: "Nombre corregido",
    });
    return Promise.resolve(Response.json(resultadoEdicion));
  };
  const editar = {
    accion: "editar",
    actual: " MED-001 ",
    exequatur: " MED-002 ",
    nombre: " Nombre corregido ",
    administrador: true,
  };
  igual((await llamar({ accion: "listar" }, pedir)).status, 403);
  igual((await llamar(editar, pedir, "qa")).status, 403);
  autorizacionVencida = true;
  igual((await llamar({ accion: "listar" }, pedir, "qa")).status, 403);
  igual(invocaciones, 0);
  rol = administrador;
  autorizacionVencida = false;
  const lista = await llamar({ accion: "listar" }, pedir, "qa");
  igual(lista.status, 200);
  igual(await lista.json(), { usuarios: [medico, administrador] });
  for (
    const datos of [
      { ...editar, actual: "" },
      { ...editar, exequatur: "a".repeat(41) },
      { ...editar, nombre: " ".repeat(4) },
      { ...editar, nombre: "n".repeat(301) },
    ]
  ) {
    igual((await llamar(datos, pedir, "qa")).status, 400);
  }
  igual(invocaciones, 1);
  for (const estado of [200, 404, 409]) {
    resultadoEdicion = estado;
    igual((await llamar(editar, pedir, "qa")).status, estado);
  }
});

Deno.test("Una cuenta que cambia de exequátur durante el acceso debe volver a identificarse", async () => {
  for (const identidad of [null, { ...medico, exequatur: "med-002" }]) {
    const pedir: typeof fetch = (ruta) => {
      if (String(ruta).endsWith("gineco_alias_cuenta")) {
        return Promise.resolve(Response.json(alias));
      }
      if (String(ruta).endsWith("gineco_datos_cuenta")) {
        return Promise.resolve(Response.json(identidad));
      }
      return Promise.resolve(Response.json({
        access_token: "sesion-ficticia",
        user: { app_metadata: { gineco: medico } },
      }));
    };
    igual(
      (await llamar({ accion: "entrar", ...medico, clave: "nueva123" }, pedir))
        .status,
      401,
    );
  }
});

Deno.test("Un alta con exequátur histórico no crea una segunda cuenta", async () => {
  const pedir: typeof fetch = (ruta) => {
    if (String(ruta).endsWith("/auth/v1/user")) {
      return Promise.resolve(
        Response.json({ app_metadata: { gineco: administrador } }),
      );
    }
    igual(String(ruta).endsWith("gineco_alias_cuenta"), true);
    return Promise.resolve(Response.json(null));
  };
  igual(
    (await llamar(
      { accion: "registrar", ...medico, clave: "nueva123" },
      pedir,
      "qa",
    ))
      .status,
    409,
  );
});

Deno.test("Solo el administrador validado en Auth registra una cuenta médica", async () => {
  let permitido = false;
  const pedir: typeof fetch = (ruta, opciones) => {
    if (String(ruta).endsWith("/auth/v1/user")) {
      igual(
        new Headers(opciones?.headers).get("Authorization"),
        "Bearer sesion-ficticia",
      );
      return Promise.resolve(
        Response.json({
          app_metadata: { gineco: { ...medico, administrador: permitido } },
        }),
      );
    }
    if (String(ruta).endsWith("gineco_alias_cuenta")) {
      return Promise.resolve(Response.json(alias));
    }
    const cuenta = JSON.parse(String(opciones?.body));
    igual(cuenta.app_metadata.gineco, medico);
    igual(cuenta.email_confirm, true);
    return Promise.resolve(Response.json({ id: "id-ficticio" }));
  };
  const datos = {
    accion: "registrar",
    exequatur: medico.exequatur,
    nombre: medico.nombre,
    clave: "ficticia",
    administrador: true,
  };
  igual((await llamar(datos, pedir)).status, 403);
  igual((await llamar(datos, pedir, "sesion-ficticia")).status, 403);
  permitido = true;
  igual((await llamar(datos, pedir, "sesion-ficticia")).status, 201);
});

Deno.test("El vínculo requiere código válido y una autorización de un solo uso", async () => {
  let usado = false;
  const pedir: typeof fetch = (ruta, opciones) => {
    if (String(ruta).endsWith("gineco_consumir_vinculo")) {
      const aceptado = !usado;
      usado = true;
      return Promise.resolve(Response.json(aceptado));
    }
    if (String(ruta).endsWith("gineco_alias_cuenta")) {
      return Promise.resolve(Response.json(alias));
    }
    const cuenta = JSON.parse(String(opciones?.body));
    igual(cuenta.app_metadata.gineco.administrador, true);
    return Promise.resolve(Response.json({ id: "id-ficticio" }));
  };
  const datos = {
    accion: "vincular",
    exequatur: medico.exequatur,
    nombre: medico.nombre,
    clave: "ficticia",
  };
  igual((await llamar({ ...datos, codigo: "incorrecto" }, pedir)).status, 400);
  igual(
    (await llamar({ ...datos, codigo: "a".repeat(64) }, pedir)).status,
    201,
  );
  igual(
    (await llamar({ ...datos, codigo: "a".repeat(64) }, pedir)).status,
    403,
  );
});

Deno.test("Restablecer pide administrador y consulta la cuenta central antes de actualizar", async () => {
  let tieneAlias = false;
  let estadoActualizacion = 200;
  const pedir: typeof fetch = (ruta, opciones) => {
    if (String(ruta).endsWith("/auth/v1/user")) {
      return Promise.resolve(
        Response.json({
          app_metadata: { gineco: { ...medico, administrador: true } },
        }),
      );
    }
    if (String(ruta).endsWith("gineco_alias_cuenta")) {
      return Promise.resolve(Response.json(tieneAlias ? alias : null));
    }
    if (String(ruta).endsWith("gineco_usuario_de_alias")) {
      return Promise.resolve(Response.json("id-ficticio"));
    }
    igual(opciones?.method, "PUT");
    igual(JSON.parse(String(opciones?.body)), { password: "clave-nueva" });
    return Promise.resolve(
      Response.json({ id: "id-ficticio" }, { status: estadoActualizacion }),
    );
  };
  const datos = {
    accion: "restablecer",
    exequatur: medico.exequatur,
    clave: "clave-nueva",
  };
  igual((await llamar(datos, pedir, "sesion-ficticia")).status, 404);
  tieneAlias = true;
  igual((await llamar(datos, pedir, "sesion-ficticia")).status, 200);
  igual(
    (await llamar({ ...datos, clave: "corta" }, pedir, "sesion-ficticia"))
      .status,
    400,
  );
  estadoActualizacion = 422;
  igual((await llamar(datos, pedir, "sesion-ficticia")).status, 409);
  estadoActualizacion = 500;
  igual((await llamar(datos, pedir, "sesion-ficticia")).status, 503);
});

Deno.test("Rechaza métodos, tamaños y solicitudes inválidas antes de llamar a Auth", async () => {
  const prohibido: typeof fetch = () =>
    Promise.reject(new Error("No hubo llamada esperada"));
  igual(
    (await atender(
      new Request("https://gineco.test"),
      configuracion,
      prohibido,
    )).status,
    405,
  );
  const jsonInvalido = new Request("https://gineco.test", {
    method: "POST",
    body: "{",
  });
  igual((await atender(jsonInvalido, configuracion, prohibido)).status, 400);
  igual(
    (await llamar({ accion: "entrar", sobrante: "x".repeat(4096) }, prohibido))
      .status,
    413,
  );
  igual((await llamar(null, prohibido)).status, 400);
  igual((await llamar({ accion: 4 }, prohibido)).status, 400);
  igual((await llamar({ accion: "desconocida" }, prohibido, "qa")).status, 400);
  igual(
    (await llamar({
      accion: "entrar",
      exequatur: "a".repeat(41),
      clave: "ficticia",
    }, prohibido)).status,
    401,
  );
  igual(
    (await llamar({ accion: "entrar", exequatur: "M", clave: 0 }, prohibido))
      .status,
    401,
  );
});

Deno.test("Credenciales desconocidas y fallos de Auth devuelven resultados genéricos", async () => {
  for (
    const [estado, esperado] of [[400, 401], [401, 401], [429, 429], [503, 503]]
  ) {
    const pedir: typeof fetch = (ruta, opciones) => {
      if (String(ruta).endsWith("gineco_alias_cuenta")) {
        return Promise.resolve(Response.json(null));
      }
      igual(
        JSON.parse(String(opciones?.body)).email.endsWith(
          "@cuentas.gineco.invalid",
        ),
        true,
      );
      return Promise.resolve(
        new Response("detalle privado", { status: estado }),
      );
    };
    const respuesta = await llamar({
      accion: "entrar",
      exequatur: "M",
      clave: "ficticia",
    }, pedir);
    igual(respuesta.status, esperado);
    igual(await respuesta.json(), {});
  }
  const sinRol: typeof fetch = (ruta) =>
    Promise.resolve(Response.json(
      String(ruta).endsWith("gineco_alias_cuenta")
        ? alias
        : { user: { user_metadata: { gineco: medico } } },
    ));
  igual(
    (await llamar(
      { accion: "entrar", exequatur: "M", clave: "ficticia" },
      sinRol,
    )).status,
    401,
  );
});

Deno.test("Una sesión vencida o un alta duplicada no da acceso nuevo", async () => {
  let autorizar = false;
  const pedir: typeof fetch = (ruta) => {
    if (String(ruta).endsWith("/auth/v1/user")) {
      return Promise.resolve(
        autorizar
          ? Response.json({
            app_metadata: { gineco: { ...medico, administrador: true } },
          })
          : Response.json({}, { status: 401 }),
      );
    }
    if (String(ruta).endsWith("gineco_alias_cuenta")) {
      return Promise.resolve(Response.json(alias));
    }
    return Promise.resolve(Response.json({}, { status: 422 }));
  };
  const datos = { accion: "registrar", ...medico, clave: "ficticia" };
  igual((await llamar(datos, pedir, "token-qa")).status, 403);
  autorizar = true;
  igual(
    (await llamar({ ...datos, nombre: "" }, pedir, "token-qa")).status,
    400,
  );
  igual((await llamar(datos, pedir, "token-qa")).status, 409);
});
Deno.test("El perfil profesional valida la matrícula y la especialidad antes de editar", async () => {
  const datos = {
    accion: "editar",
    actual: "med-001",
    exequatur: "Med-001",
    nombre: "Médica",
    matricula: "055",
    especialidad: " Obstetricia ",
  };
  let ediciones = 0;
  const pedir: typeof fetch = (ruta, opciones) => {
    if (String(ruta).endsWith("/auth/v1/user")) {
      return Promise.resolve(
        Response.json({ app_metadata: { gineco: administrador } }),
      );
    }
    igual(String(ruta).endsWith("gineco_editar_profesional"), true);
    const cuerpo = JSON.parse(String(opciones?.body));
    igual(cuerpo.matricula, "055");
    igual(cuerpo.especialidad, "Obstetricia");
    ediciones++;
    return Promise.resolve(Response.json(200));
  };
  for (
    const cambio of [{ matricula: " " }, { especialidad: 42 }, {
      especialidad: "s".repeat(301),
    }]
  ) {
    igual((await llamar({ ...datos, ...cambio }, pedir, "qa")).status, 400);
  }
  igual((await llamar(datos, pedir, "qa")).status, 200);
  igual(ediciones, 1);
});
