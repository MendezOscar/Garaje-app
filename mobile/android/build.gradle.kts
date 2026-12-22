allprojects {
    repositories {
        google()
        mavenCentral()
    }
}

val newBuildDir: Directory =
    rootProject.layout.buildDirectory
        .dir("../../build")
        .get()
rootProject.layout.buildDirectory.value(newBuildDir)

subprojects {
    val newSubprojectBuildDir: Directory = newBuildDir.dir(project.name)
    project.layout.buildDirectory.value(newSubprojectBuildDir)
}
// Hay plugins que todavía se declaran contra el SDK 34, y AGP 9 se niega a compilar la app
// contra el 36 con una dependencia más vieja. Se les sube acá: el compileSdk sólo dice contra
// qué APIs se compila, no cambia el targetSdk ni el minSdk, que son los que deciden en qué
// teléfonos corre y con qué permisos.
subprojects {
    afterEvaluate {
        (extensions.findByName("android") as? com.android.build.api.dsl.LibraryExtension)
            ?.let { if ((it.compileSdk ?: 0) < 36) it.compileSdk = 36 }
    }
}

subprojects {
    // `receive_sharing_intent` fija la versión de Java de su lado —la 11— y deja Kotlin en la
    // del JDK con el que se construye, hoy la 21. Gradle corta al ver las dos distintas, y el
    // error solo sale al armar el paquete de release, no al analizar ni al correr en
    // depuración. Se baja Kotlin a la de su Java; lo contrario no se puede, esa la fija él al
    // evaluarse. Si el plugin cambia de versión de Java, Gradle vuelve a cortar diciendo las
    // dos cifras: el número de aquí es el de la izquierda. Antes de AGP 9 era la 1.8.
    if (name == "receive_sharing_intent") {
        tasks.withType<org.jetbrains.kotlin.gradle.tasks.KotlinCompile>().configureEach {
            compilerOptions.jvmTarget.set(org.jetbrains.kotlin.gradle.dsl.JvmTarget.JVM_11)
        }
    }

    project.evaluationDependsOn(":app")
}

tasks.register<Delete>("clean") {
    delete(rootProject.layout.buildDirectory)
}
